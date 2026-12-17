using System.Text.Json;
using System.Text.Json.Serialization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Data;

namespace Sanet.MakaMek.Tools.BotAgent.Models;

/// <summary>
/// Serializes <see cref="UnitStateData"/> with its fact-based fields while also writing the legacy
/// <c>statusFlags</c> representation. When reading a request from an older BotContainer, missing
/// facts are derived from those flags so posture and shutdown state survive a one-sided rollout.
/// </summary>
public sealed class UnitStateDataJsonConverter : JsonConverter<UnitStateData>
{
    private const string LegacyStatusFlagsProperty = "statusFlags";

    public override UnitStateData Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected a UnitStateData object.");

        IReadOnlyList<UnitPartStateData>? unitPartStates = null;
        IReadOnlyList<PathSegmentData>? movementPathSegments = null;
        HexPositionData? position = null;
        IReadOnlyList<WeaponTargetData>? declaredWeaponTargets = null;
        var currentHeat = 0;
        var isProne = false;
        ShutdownData? shutdownData = null;
        var isDestroyedOutright = false;
        var sawIsProne = false;
        var sawShutdownData = false;
        var sawIsDestroyedOutright = false;
        var legacyFlags = UnitStatus.None;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                break;
            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Expected a UnitStateData property name.");

            var propertyName = reader.GetString();
            reader.Read();

            if (IsProperty(propertyName, LegacyStatusFlagsProperty))
            {
                legacyFlags = ReadLegacyStatusFlags(ref reader);
            }
            else if (IsProperty(propertyName, "unitPartStates"))
            {
                unitPartStates = JsonSerializer.Deserialize<IReadOnlyList<UnitPartStateData>?>(ref reader, options);
            }
            else if (IsProperty(propertyName, "movementPathSegments"))
            {
                movementPathSegments = JsonSerializer.Deserialize<IReadOnlyList<PathSegmentData>?>(ref reader, options);
            }
            else if (IsProperty(propertyName, "position"))
            {
                position = JsonSerializer.Deserialize<HexPositionData?>(ref reader, options);
            }
            else if (IsProperty(propertyName, "declaredWeaponTargets"))
            {
                declaredWeaponTargets = JsonSerializer.Deserialize<IReadOnlyList<WeaponTargetData>?>(ref reader, options);
            }
            else if (IsProperty(propertyName, "currentHeat"))
            {
                currentHeat = reader.GetInt32();
            }
            else if (IsProperty(propertyName, "isProne"))
            {
                isProne = reader.GetBoolean();
                sawIsProne = true;
            }
            else if (IsProperty(propertyName, "shutdownData"))
            {
                shutdownData = reader.TokenType == JsonTokenType.Null
                    ? null
                    : JsonSerializer.Deserialize<ShutdownData?>(ref reader, options);
                sawShutdownData = true;
            }
            else if (IsProperty(propertyName, "isDestroyedOutright"))
            {
                isDestroyedOutright = reader.GetBoolean();
                sawIsDestroyedOutright = true;
            }
            else
            {
                reader.Skip();
            }
        }

        if (!sawIsProne && (legacyFlags & UnitStatus.Prone) != 0)
            isProne = true;
        if (!sawShutdownData && (legacyFlags & UnitStatus.Shutdown) != 0)
        {
            shutdownData = new ShutdownData
            {
                Reason = ShutdownReason.Heat,
                Turn = 0
            };
        }
        if (!sawIsDestroyedOutright && (legacyFlags & UnitStatus.Destroyed) != 0)
            isDestroyedOutright = true;

        return new UnitStateData
        {
            UnitPartStates = unitPartStates,
            MovementPathSegments = movementPathSegments,
            Position = position,
            DeclaredWeaponTargets = declaredWeaponTargets,
            CurrentHeat = currentHeat,
            IsProne = isProne,
            ShutdownData = shutdownData,
            IsDestroyedOutright = isDestroyedOutright
        };
    }

    public override void Write(
        Utf8JsonWriter writer,
        UnitStateData value,
        JsonSerializerOptions options)
    {
        writer.WriteStartObject();

        writer.WritePropertyName("unitPartStates");
        JsonSerializer.Serialize(writer, value.UnitPartStates, options);

        writer.WritePropertyName("movementPathSegments");
        JsonSerializer.Serialize(writer, value.MovementPathSegments, options);

        writer.WritePropertyName("position");
        JsonSerializer.Serialize(writer, value.Position, options);

        writer.WritePropertyName("declaredWeaponTargets");
        JsonSerializer.Serialize(writer, value.DeclaredWeaponTargets, options);

        writer.WriteNumber("currentHeat", value.CurrentHeat);
        writer.WriteBoolean("isProne", value.IsProne);

        writer.WritePropertyName("shutdownData");
        JsonSerializer.Serialize(writer, value.ShutdownData, options);

        writer.WriteBoolean("isDestroyedOutright", value.IsDestroyedOutright);

        WriteLegacyStatusFlags(writer, value);
        writer.WriteEndObject();
    }

    private static void WriteLegacyStatusFlags(Utf8JsonWriter writer, UnitStateData value)
    {
        var flags = UnitStatus.None;
        if (value.ShutdownData.HasValue) flags |= UnitStatus.Shutdown;
        if (value.IsProne) flags |= UnitStatus.Prone;
        if (value.IsDestroyedOutright || IsDestroyedByPartState(value)) flags |= UnitStatus.Destroyed;

        writer.WritePropertyName(LegacyStatusFlagsProperty);
        if (flags == UnitStatus.None)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartArray();
        foreach (var flag in Enum.GetValues<UnitStatus>())
        {
            if (flag != UnitStatus.None && (flags & flag) == flag)
                writer.WriteNumberValue((int)flag);
        }
        writer.WriteEndArray();
    }

    private static UnitStatus ReadLegacyStatusFlags(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return UnitStatus.None;
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return UnitStatus.None;
        }

        var flags = UnitStatus.None;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var numericFlag))
            {
                flags |= (UnitStatus)numericFlag;
            }
            else if (reader.TokenType == JsonTokenType.String &&
                     Enum.TryParse<UnitStatus>(reader.GetString(), ignoreCase: true, out var namedFlag))
            {
                flags |= namedFlag;
            }
            else
            {
                reader.Skip();
            }
        }

        return flags;
    }

    /// <summary>
    /// Infers destroyed state from serialized part damage for legacy consumers that only understand status flags.
    /// This covers the common critical-damage cases (head/center-torso destroyed) without exposing new fields.
    /// </summary>
    private static bool IsDestroyedByPartState(UnitStateData value)
    {
        if (value.UnitPartStates is not { Count: > 0 } parts)
            return false;

        foreach (var part in parts)
        {
            if (part.CurrentStructure is not 0 && !part.IsBlownOff)
                continue;

            if (part.Location is PartLocation.Head or PartLocation.CenterTorso)
                return true;
        }

        return false;
    }

    private static bool IsProperty(string? propertyName, string expected) =>
        string.Equals(propertyName, expected, StringComparison.OrdinalIgnoreCase);
}
