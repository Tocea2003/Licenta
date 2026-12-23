using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Tursib.Transit.Geometry;
using Tursib.Transit.Network;
using Tursib.Transit.Validation;

namespace BusSimulator
{
    /// <summary>
    /// Reads a recording of real positions: gzip (possibly several members, possibly still being
    /// written), one JSON answer per line: <c>at</c> (ISO time of the answer) and <c>vehicles</c>
    /// with <c>id, line, lat, lon, stop, age</c> (<c>age</c> = seconds since the position was taken).
    /// </summary>
    sealed record PositionRecording(
        IReadOnlyList<PositionReport> Reports,
        IReadOnlyList<long> SnapshotUnix,
        int RawRows,
        int DeadRows,
        double RowsPerAnswer,
        int VehiclesPerAnswerMax,
        IReadOnlyDictionary<string, int> UnknownLines)
    {
        /// <summary>Rows older than this are vehicles that stopped reporting.</summary>
        private const double DeadAfterSec = 120;

        public static PositionRecording Read(string path, TransitNetwork net)
        {
            var reports = new List<PositionReport>();
            var snapshots = new List<long>();
            var lastOf = new Dictionary<string, long>(StringComparer.Ordinal);
            var unknown = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            int raw = 0, dead = 0, max = 0;

            using var reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
            while (ReadLine(reader) is { } line)
            {
                JsonDocument doc;
                try { doc = JsonDocument.Parse(line); }
                catch (JsonException) { continue; } // a line cut short
                using (doc)
                {
                    var at = doc.RootElement.GetProperty("at").GetDateTimeOffset().ToUnixTimeMilliseconds() / 1000.0;
                    snapshots.Add((long)Math.Round(at));
                    var inAnswer = 0;
                    foreach (var v in doc.RootElement.GetProperty("vehicles").EnumerateArray())
                    {
                        raw++;
                        inAnswer++;
                        var age = v.GetProperty("age").GetDouble();
                        if (age > DeadAfterSec) { dead++; continue; }

                        var id = v.GetProperty("id").GetString()!;
                        var number = v.GetProperty("line").GetString() ?? "";
                        var routeId = RouteOf(number, net);
                        if (routeId is null)
                        {
                            if (!unknown.TryGetValue(number, out var ids)) unknown[number] = ids = [];
                            ids.Add(id);
                        }

                        // age is a whole number, so the same position can seem to move by a second between answers
                        var taken = (long)Math.Round(at - age);
                        if (lastOf.TryGetValue(id, out var last) && taken <= last + 1) continue;
                        lastOf[id] = taken;
                        reports.Add(new PositionReport(taken, id, routeId,
                            new GeoPoint(v.GetProperty("lat").GetDouble(), v.GetProperty("lon").GetDouble()),
                            v.TryGetProperty("stop", out var stop) && stop.ValueKind == JsonValueKind.String ? stop.GetString() : null));
                    }
                    max = Math.Max(max, inAnswer);
                }
            }
            return new PositionRecording(reports, snapshots, raw, dead,
                snapshots.Count == 0 ? 0 : (double)raw / snapshots.Count, max,
                unknown.ToDictionary(u => u.Key, u => u.Value.Count));
        }

        /// <summary>The public line number is the route id, except E1..E8 = 71..78.</summary>
        public static int? RouteOf(string line, TransitNetwork net)
        {
            var isExpress = line.StartsWith('E');
            if (!int.TryParse(isExpress ? line[1..] : line, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
            var routeId = isExpress ? 70 + number : number;
            return net.TripsFor(routeId).Count > 0 ? routeId : null;
        }

        private static string? ReadLine(StreamReader reader)
        {
            try { return reader.ReadLine(); }
            catch (InvalidDataException) { return null; } // the recorder is in the middle of a write
        }
    }
}
