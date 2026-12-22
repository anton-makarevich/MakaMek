using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Models.Logger;
using Sanet.Transport.SignalR.Client.Publishers;
using Sanet.Transport.SignalR.Client.Relay;

namespace Sanet.MakaMek.Core.Services.Transport.Relay;

/// <summary>
/// Builds the ticket-refresh callback a relay publisher invokes when its connection closes,
/// so it can obtain a fresh ticket and rebuild the connection while the room session remains valid.
/// </summary>
internal static class RelayRoomClientExtensions
{
    extension(IRelayRoomClient roomClient)
    {
        /// <summary>
        /// Creates a callback bound to the room code, session token and relay options captured
        /// at publish time, so ticket refresh keeps working after the caller clears its current
        /// room state (for example after locking the room).
        /// </summary>
        public Func<CancellationToken, Task<RelayTicketRefresh?>> CreateTicketRefresh(
            string roomCode,
            string sessionToken,
            RelayClientOptions relayOptions,
            ILogger logger) =>
            async cancellationToken =>
            {
                var ticketResult = await roomClient.GetRelayTicket(
                    roomCode,
                    sessionToken,
                    cancellationToken,
                    relayOptions);

                if (ticketResult.Success
                    && !string.IsNullOrWhiteSpace(ticketResult.Ticket)
                    && ticketResult.ExpiresAt is { } expiresAt)
                    return new RelayTicketRefresh(ticketResult.Ticket, expiresAt);
                logger.LogFailedToRefreshRelayTicket(
                    roomCode,
                    ticketResult.Error?.Code,
                    ticketResult.Error?.Message);
                return null;

            };
    }
}
