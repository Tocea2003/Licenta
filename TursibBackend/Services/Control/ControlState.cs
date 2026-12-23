using Tursib.Transit.Control;

namespace TursibBackend.Services.Control;

/// <summary>
/// The control loop's state: the advices and their fate. Always registered (like
/// <see cref="Twin.NetworkState"/>), so the read endpoint answers "off" instead of failing when
/// control is not running. Thread-safe: the twin loop writes decisions, the MQTT client writes the
/// vehicles' answers, requests read.
/// </summary>
public sealed class ControlState
{
    private readonly object _gate = new();
    private readonly HoldAdviceBook _book = new();
    private readonly HashSet<string> _changed = new(StringComparer.Ordinal);

    private volatile string? _policy;

    public bool Enabled => _policy is not null;

    /// <summary>Label of the running policy with its parameters; null when control is off.</summary>
    public string? Policy => _policy;

    public void Activate(string policy) => _policy = policy;

    /// <summary>Runs a read-and-decide step against the book under the lock.</summary>
    public T Read<T>(Func<HoldAdviceBook, T> read)
    {
        lock (_gate) return read(_book);
    }

    /// <summary>Changes the book; the returned advices are queued for the next SignalR push.</summary>
    public IReadOnlyList<HoldAdvice> Change(Func<HoldAdviceBook, IEnumerable<HoldAdvice?>> change)
    {
        lock (_gate)
        {
            var changed = change(_book).OfType<HoldAdvice>().ToList();
            foreach (var advice in changed)
                _changed.Add(advice.Id);
            return changed;
        }
    }

    /// <summary>Advices whose state changed since the previous call, each in its latest state.</summary>
    public IReadOnlyList<HoldAdvice> DrainChanged()
    {
        lock (_gate)
        {
            var result = _changed.Select(_book.Find).OfType<HoldAdvice>().OrderBy(a => a.IssuedAt).ToList();
            _changed.Clear();
            return result;
        }
    }

    public IReadOnlyList<HoldAdvice> List(int? routeId, int limit)
    {
        lock (_gate) return _book.List(routeId, limit);
    }
}
