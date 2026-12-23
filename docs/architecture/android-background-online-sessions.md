# Android Online Sessions in the Background

**Decision (issue #2091):** Option A — on Android, an active online game session keeps the app process and relay connection alive during an ordinary app switch. This applies to both the authoritative host and a guest (client). The chosen behavior does **not** add command replay or state resync; those remain with #1231.

## Why Option A for guests

Without background protection Android can freeze a guest process and close its relay WebSocket. Even after ticket-refresh reconnect (#2089 / PR #2100) re-establishes transport, commands sent during the gap are not replayed and the closed-transport path can end the game for that guest. Keeping the guest connected during an ordinary app switch prevents both problems without changing the relay protocol or host-migration policy.

## Shared lifetime abstraction

`Sanet.MakaMek.Core.Services.Transport.IOnlineSessionLifetime` is the platform-neutral contract:

- `Acquire(OnlineSessionRole role)` requests background execution resources for a host or guest session. Repeated calls are idempotent.
- `Release()` releases those resources once no online session remains. Repeated calls are idempotent.

Non-Android heads register `NoOpOnlineSessionLifetime`. The Android head registers `AndroidOnlineSessionLifetime`, which starts and stops `OnlineSessionForegroundService` (a non-sticky `specialUse` foreground service with a low-importance ongoing notification). The service shows role-specific text ("Hosting online game" for the host, "Playing online game" for a guest) and stops on task removal.

### Host ownership (`GameManager`)

`GameManager` acquires the lifetime with `OnlineSessionRole.Host` at the start of `InitializeLobbyOnline`, before any asynchronous hosting work. It keeps the lifetime active for the lobby and battle, including failed room-lock retries, and releases it when no relay publisher or pending online initialization remains — on successful `StopHosting`, local/LAN reset, cancellation/failure cleanup, and dispose. The host owns the authoritative `ServerGame`, relay room lifecycle (`Create`/`Ready`/`Lock`) and command logging.

### Guest ownership (`GameConnector`)

`GameConnector` acquires the lifetime with `OnlineSessionRole.Guest` at the start of `JoinOnline`, before the first asynchronous relay step, and keeps it active while connected or reconnecting through the relay's ticket-refresh recovery path. It releases the lifetime when:

- joining fails, is cancelled, or publisher creation/installation fails and no previous online session is connected (a failed rejoin of an already-connected guest keeps it active);
- the relay reports terminal host loss (`HostDisconnected`), matching the existing game-ending policy;
- `Disconnect` / `Dispose` / `DisposeAsync` tears the session down. When a joined game navigates to the battle map, the join screen hands the same connector to the battle-map session lifecycle, which disconnects it before returning to the menu or showing end-game results (and on dispose fallback), so leaving or ending the game stops the keepalive/notification instead of waiting for the setup screen to be recreated.

The guest does not run `ServerGame`, create/lock rooms, or participate in host migration. It only keeps its client transport and room membership alive during the switch; leaving the game ends that membership and stops the notification.

## Platform and policy boundaries

- Existing relay protocol, REST room lifecycle, host-loss behavior, and no-host-migration policy are unchanged.
- State resync, command log replay, and persistence remain out of scope (#1231).
- Process death, force-stop, and swipe-away are not recovered: the foreground service is `NotSticky` and never recreates a session. Removing the task stops the service and notification.
- On Android 13+, `POST_NOTIFICATIONS` is requested once from the foreground Activity the first time an online session starts. The request is remembered in app preferences so denial does not trigger repeated prompts; denial does not block hosting or joining, and the service still protects the session. If the permission is granted after the service has started, the notification is refreshed so the ongoing session notice appears.
- Other platforms continue to use the no-op lifetime.

## Verification

Core unit tests cover host lifetime transitions and guest lifetime acquisition/release on join success, configuration errors, relay failures, cancellation, rejoin failure while connected, host disconnect and reconnect failure, `Disconnect`, `Dispose`, `DisposeAsync`, and LAN-only paths that must not touch the lifetime. Device verification on Android should confirm an ordinary 60-second/five-minute app switch during a joined online game keeps commands flowing in both directions, and leaving/ending the game removes the notification and stops the foreground service.
