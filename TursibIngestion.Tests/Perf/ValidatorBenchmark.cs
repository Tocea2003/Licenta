using System.Diagnostics;
using System.Globalization;
using System.Text;
using Tursib.Contracts;
using Xunit;

namespace TursibIngestion.Tests.Perf;

/// <summary>A benchmark, not a check: skipped unless RUN_PERF=1 (same switch as the backend's twin benchmark).</summary>
public sealed class PerfFactAttribute : FactAttribute
{
    public PerfFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_PERF") != "1")
            Skip = "Benchmark: set RUN_PERF=1 (and build with -c Release) to run it.";
    }
}

/// <summary>
/// Single-thread throughput of <see cref="PositionValidator"/> (JSON parsing included), stage 5B.
/// <c>RUN_PERF=1 PERF_OUT=/tmp/perf dotnet test TursibIngestion.Tests -c Release --filter "FullyQualifiedName~ValidatorBenchmark"</c>
/// </summary>
public class ValidatorBenchmark
{
    private const int Warmup = 1_000_000;
    private const int Batches = 200;
    private const int PerBatch = 5_000;

    [PerfFact]
    public void Throughput_ByOutcome()
    {
        const string topic = "tursib/vehicles/12/route_12_bus_0/position";
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var valid = new VehiclePosition
        {
            VehicleId = "route_12_bus_0", RouteId = 12, RouteNumber = "12", RouteName = "Linia 12",
            Latitude = 45.7983, Longitude = 24.1256, Timestamp = 1_799_999_999, Speed = 32.5, Heading = 90, Occupancy = 40,
            Status = "in_transit", DirectionId = 0, TripId = "12-0-0800-WEEKDAY", NextStationId = 101, NextStationName = "Gara", NextStationEta = 60
        };

        Measure("valid", topic, ContractJson.Serialize(valid), null);
        Measure("out_of_service_area", topic, ContractJson.Serialize(valid with { Latitude = 44.43 }), "out_of_service_area");
        Measure("invalid_trip_id", topic, ContractJson.Serialize(valid with { TripId = new string('x', 65) }), "invalid_trip_id");
        Measure("malformed_json", topic, Encoding.UTF8.GetBytes("{\"vehicleId\":\"route_12_bus_0\",\"routeId\":12,"), "malformed_json");
        Measure("unexpected_topic", "other/topic", ContractJson.Serialize(valid), "unexpected_topic");

        void Measure(string name, string t, byte[] payload, string? reason)
        {
            for (var i = 0; i < Warmup / (reason == "malformed_json" ? 10 : 1); i++) PositionValidator.Validate(t, payload, now);
            Assert.Equal(reason, PositionValidator.Validate(t, payload, now).Reason);

            // One message is far below the timer's resolution, so each sample is a batch.
            var us = new double[Batches];
            for (var b = 0; b < Batches; b++)
            {
                var start = Stopwatch.GetTimestamp();
                for (var i = 0; i < PerBatch; i++) PositionValidator.Validate(t, payload, now);
                us[b] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / PerBatch;
            }
            Array.Sort(us);
            Report(string.Create(CultureInfo.InvariantCulture,
                $"{name},{payload.Length},{Batches},{PerBatch},{us.Average():F3},{us[Batches * 95 / 100 - 1]:F3},{us[^1]:F3},{1e6 / us.Average():F0}"));
        }
    }

    private static void Report(string row)
    {
        var dir = Environment.GetEnvironmentVariable("PERF_OUT") is { Length: > 0 } d ? d : Path.GetTempPath();
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "validator.csv");
        if (!File.Exists(path))
            File.WriteAllText(path, "run,outcome,payload_bytes,batches,messages_per_batch,mean_us,p95_batch_us,max_batch_us,messages_per_sec\n");
        File.AppendAllText(path, $"{Environment.GetEnvironmentVariable("PERF_RUN") ?? "1"},{row}\n");
        Console.WriteLine($"[validator] {row}");
    }
}
