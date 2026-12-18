namespace Tursib.Transit.Simulation;

/// <summary>
/// A tiny deterministic random stream (splitmix64) with the distributions the simulation
/// needs. Each stochastic value in the engine is drawn from a stream seeded by a stable hash
/// of (run seed, trip id, stop index, kind), so two runs — or two holding policies — see the
/// identical underlying draws (common random numbers). That makes paired stage-4 experiments
/// reproducible: a difference in outcome comes from the policy, not from different luck.
/// </summary>
public struct SimRandom
{
    private ulong _state;

    public SimRandom(ulong seed) => _state = seed;

    /// <summary>
    /// A stream seeded by a stable 64-bit hash of (<paramref name="seed"/>,
    /// <paramref name="tripId"/>, <paramref name="stopIndex"/>, <paramref name="kind"/>).
    /// The same arguments always produce the same stream, independent of draw order elsewhere.
    /// </summary>
    public static SimRandom For(int seed, string tripId, int stopIndex, string kind)
    {
        // FNV-1a over a canonical byte sequence of the key components.
        const ulong fnvOffset = 14695981039346656037UL;
        const ulong fnvPrime = 1099511628211UL;
        var h = fnvOffset;
        h = Fold(h, fnvPrime, unchecked((uint)seed));
        foreach (var c in tripId) { h ^= c; h *= fnvPrime; }
        h ^= 0x1F; h *= fnvPrime; // separator
        h = Fold(h, fnvPrime, unchecked((uint)stopIndex));
        h ^= 0x1F; h *= fnvPrime;
        foreach (var c in kind) { h ^= c; h *= fnvPrime; }
        // splitmix64 is weak if seeded with 0; the mix below handles any value.
        return new SimRandom(h);
    }

    private static ulong Fold(ulong h, ulong prime, uint value)
    {
        for (var i = 0; i < 4; i++)
        {
            h ^= (byte)(value >> (i * 8));
            h *= prime;
        }
        return h;
    }

    /// <summary>Next raw 64-bit value (splitmix64).</summary>
    public ulong NextUInt64()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>Uniform in [min, max).</summary>
    public double NextDouble(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>Standard normal (Box–Muller).</summary>
    public double NextNormal()
    {
        var u1 = NextDouble();
        if (u1 < 1e-12) u1 = 1e-12;
        var u2 = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>
    /// Log-normal multiplier with mean 1 and coefficient of variation <paramref name="cv"/>
    /// (so travel/dwell noise scales a base value without biasing it). cv &lt;= 0 returns 1.
    /// </summary>
    public double NextLogNormalUnitMean(double cv)
    {
        if (cv <= 0) return 1.0;
        var sigma2 = Math.Log(1.0 + cv * cv);
        var sigma = Math.Sqrt(sigma2);
        var mu = -0.5 * sigma2;
        return Math.Exp(mu + sigma * NextNormal());
    }

    /// <summary>Poisson(<paramref name="lambda"/>) count (Knuth for small means, normal approximation for large).</summary>
    public int NextPoisson(double lambda)
    {
        if (!(lambda > 0)) return 0;
        if (lambda < 30.0)
        {
            var l = Math.Exp(-lambda);
            var k = 0;
            var p = 1.0;
            do
            {
                k++;
                p *= NextDouble();
            }
            while (p > l);
            return k - 1;
        }
        var approx = (int)Math.Round(lambda + Math.Sqrt(lambda) * NextNormal());
        return Math.Max(0, approx);
    }
}
