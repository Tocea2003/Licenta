namespace Tursib.Contracts;

/// <summary>
/// Holding advice sent to one vehicle (stage 4C, ADR-013): when it is at <see cref="StopId"/>,
/// wait <see cref="HoldSeconds"/> more after boarding before leaving. Published on
/// <see cref="Topics.MqttCommand"/>; the vehicle answers with a <see cref="HoldCommandAck"/>.
/// </summary>
public sealed record HoldCommand
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Unique per command; redeliveries (MQTT QoS 1) carry the same id.</summary>
    public required string CommandId { get; init; }

    public required string VehicleId { get; init; }
    public int RouteId { get; init; }

    /// <summary>The GTFS trip the advice was computed for.</summary>
    public string? TripId { get; init; }

    public int StopId { get; init; }
    public int HoldSeconds { get; init; }

    /// <summary>Unix seconds.</summary>
    public long IssuedAt { get; init; }

    /// <summary>Unix seconds; a command that could not be applied by then is dropped.</summary>
    public long ExpiresAt { get; init; }

    /// <summary>The policy that decided it (for logs).</summary>
    public string? Policy { get; init; }
}

/// <summary>The vehicle's answer to a <see cref="HoldCommand"/>.</summary>
public sealed record HoldCommandAck
{
    /// <summary>The hold was added at the stop.</summary>
    public const string Applied = "applied";

    /// <summary>The command will never be applied; <see cref="Reason"/> says why.</summary>
    public const string Rejected = "rejected";

    public int SchemaVersion { get; init; } = HoldCommand.CurrentSchemaVersion;

    public required string CommandId { get; init; }
    public required string VehicleId { get; init; }

    /// <summary><see cref="Applied"/> or <see cref="Rejected"/>.</summary>
    public required string Status { get; init; }

    /// <summary>expired, stop_passed, trip_mismatch, unknown_vehicle, invalid_hold or superseded.</summary>
    public string? Reason { get; init; }

    /// <summary>Unix seconds.</summary>
    public long Timestamp { get; init; }
}
