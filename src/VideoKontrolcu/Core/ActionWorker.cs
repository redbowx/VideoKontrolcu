using System.Collections.Concurrent;

namespace VideoKontrolcu.Core;

/// <summary>
/// Klavye kancasinin geri cagirmasi 300 ms icinde donmezse Windows kancayi devre disi
/// birakir. Bu yuzden asil is (COM/WinRT cagrilari) burada, MTA bir arka plan is
/// parcaciginda sirayla yurutulur.
/// </summary>
public sealed class ActionWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue =
        new(new ConcurrentQueue<Action>(), boundedCapacity: 32);

    private readonly Thread _thread;
    private bool _disposed;

    public ActionWorker()
    {
        _thread = new Thread(Loop)
        {
            IsBackground = true,
            Name = "VideoKontrolcu.Worker"
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    /// <summary>Kuyruk doluysa is sessizce atilir (tus spamine karsi koruma).</summary>
    public void Post(Action work)
    {
        if (_disposed) return;
        try
        {
            _queue.TryAdd(work);
        }
        catch (InvalidOperationException)
        {
            // kuyruk kapandi
        }
    }

    private void Loop()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                Log.Write("Arka plan isinde hata: " + ex);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _queue.CompleteAdding(); } catch { }
    }
}
