using BeastHub.Core;

namespace BeastHub.Infrastructure;

/// <summary>One worker owns the entire sequence, including all synthetic releases.</summary>
public sealed class MacroPlaybackService(IMacroInput input) : IMacroPlayer
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _active;
    private Task _worker = Task.CompletedTask;
    private bool _disposed;

    public bool IsPlaying
    {
        get { lock (_gate) return !_worker.IsCompleted; }
    }

    public Task PlayAsync(Macro macro, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(macro);
        if (macro.Actions is not { Length: > 0 and <= MacroValidator.MaxActions })
            throw new ArgumentException("Expected a non-empty macro within the action limit.", nameof(macro));

        var snapshot = macro with { Actions = [.. macro.Actions] };
        MacroValidator.Validate(snapshot);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_worker.IsCompleted) throw new InvalidOperationException("A macro is already playing.");
            if (token.IsCancellationRequested) return Task.FromCanceled(token);
            var target = input.TargetWindow;
            if (target == 0) throw new InvalidOperationException("No external foreground window.");

            var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            _active = source;
            // Do not cancel Task.Run itself. Its finally must run even for an immediate stop.
            _worker = Task.Run(() => RunAsync(snapshot, source, target));
            return _worker;
        }
    }

    private async Task RunAsync(Macro macro, CancellationTokenSource source, nint target)
    {
        try
        {
            var token = source.Token;
            void VerifyTarget()
            {
                token.ThrowIfCancellationRequested();
                if (input.TargetWindow != target) throw new InvalidOperationException("Input focus changed.");
            }
            async Task Wait(int ms)
            {
                // Long delays must not hold synthetic keys in a newly focused app.
                while (ms > 0)
                {
                    int interval = Math.Min(ms, 150);
                    await Task.Delay(interval, token).ConfigureAwait(false);
                    VerifyTarget();
                    ms -= interval;
                }
            }
            int? remaining = macro.Mode switch
            {
                MacroPlaybackMode.NoRepeat => 1,
                MacroPlaybackMode.FixedRepeat => macro.RepeatCount,
                // Button-up and the second toggle press are handled by the binding coordinator.
                MacroPlaybackMode.RepeatWhileHolding or MacroPlaybackMode.Toggle => null,
                _ => throw new ArgumentOutOfRangeException(nameof(macro))
            };
            var releases = new List<MacroAction>(Math.Min(macro.Actions.Length, 256));
            int gap = macro.RepeatDelayMs;
            // A sequence with no waits must still yield between repetitions.
            if (gap == 0 && !macro.Actions.Any(a => a.Type == MacroActionType.Delay && a.Value > 0))
                gap = 1;

            while (true)
            {
                try
                {
                    foreach (var action in macro.Actions)
                    {
                        VerifyTarget();
                        if (action.Type == MacroActionType.Delay)
                            await Wait(action.Value).ConfigureAwait(false);
                        else
                            Emit(action, releases, token);
                    }
                }
                finally
                {
                    ReleaseAll(releases);
                }
                token.ThrowIfCancellationRequested();
                if (remaining.HasValue && --remaining == 0) break;
                await Wait(gap).ConfigureAwait(false);
            }
        }
        finally
        {
            lock (_gate) _active = null;
            source.Dispose();
        }
    }

    private void Emit(MacroAction action, List<MacroAction> releases, CancellationToken token)
    {
        switch (action.Type)
        {
            case MacroActionType.KeyDown:
            case MacroActionType.MouseDown:
                var up = action with
                {
                    Type = action.Type == MacroActionType.KeyDown ? MacroActionType.KeyUp : MacroActionType.MouseUp
                };
                bool first = !releases.Contains(up);
                if (first && input.IsDown(action))
                    throw new InvalidOperationException("An input is already held.");
                token.ThrowIfCancellationRequested();
                input.Send(action);
                if (first) releases.Add(up);
                break;
            case MacroActionType.KeyUp:
            case MacroActionType.MouseUp:
                int index = releases.IndexOf(action);
                if (index < 0) throw new InvalidOperationException("Cannot release unowned input.");
                input.Send(action);
                releases.RemoveAt(index);
                break;
            default:
                input.Send(action);
                break;
        }
    }

    private void ReleaseAll(List<MacroAction> releases)
    {
        // Never consult the canceled token here. A rejected release must not skip the
        // other keys. Retry only releases the sink reported as not inserted.
        Exception? error = null;
        for (int attempt = 0; attempt < 2 && releases.Count != 0; attempt++)
        {
            for (int i = releases.Count - 1; i >= 0; i--)
            {
                try
                {
                    input.Send(releases[i]);
                    releases.RemoveAt(i);
                }
                catch (Exception ex) { error ??= ex; }
            }
        }
        if (releases.Count != 0) throw new IOException("Windows rejected synthetic releases.", error);
    }

    private Task CancelWorker()
    {
        lock (_gate)
        {
            if (_active == null) return Task.CompletedTask;
            _active.Cancel();
            return _worker;
        }
    }

    public void Stop() => _ = CancelWorker();

    public async Task StopAsync()
    {
        try { await CancelWorker().ConfigureAwait(false); }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        // The worker never marshals to WPF. Shutdown must finish releases before exit.
        // Playback errors remain observable on the task returned by PlayAsync.
        try { StopAsync().GetAwaiter().GetResult(); }
        catch (Exception) when (_worker.IsFaulted) { }
    }
}
