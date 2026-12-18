namespace TursibBackend.Models
{
    /// <summary>
    /// One bus-bunching episode of a vehicle pair on a route/direction (table BunchingEvents),
    /// written by the digital twin when an episode opens and updated when it closes (ADR-009).
    /// </summary>
    public class BunchingEvent
    {
        public Guid Id { get; set; }
        public int RouteId { get; set; }
        public int DirectionId { get; set; }
        public string LeaderVehicleId { get; set; } = "";
        public string FollowerVehicleId { get; set; } = "";
        /// <summary>UTC time the episode opened (first bad evaluation).</summary>
        public DateTime StartedAt { get; set; }
        /// <summary>UTC time it closed; null while open.</summary>
        public DateTime? EndedAt { get; set; }
        /// <summary>Lowest observed time headway / scheduled headway (1 when only the distance rule fired).</summary>
        public double MinRatio { get; set; }
        /// <summary>Smallest distance between the two vehicles, metres.</summary>
        public double MinDistanceM { get; set; }
        /// <summary>"warning" or "bunched".</summary>
        public string MaxSeverity { get; set; } = "warning";
    }
}
