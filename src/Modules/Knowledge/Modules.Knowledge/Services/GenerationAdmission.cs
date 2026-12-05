using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>Process-wide, non-queuing admission for local generation requests.</summary>
public sealed class GenerationAdmission
{
    private readonly int _limit;
    private int _active;

    public GenerationAdmission(IOptions<KnowledgeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _limit = Math.Clamp(options.Value.Generation.MaxConcurrentRequests, 1, 4);
    }

    // A compare-and-exchange reserves a slot atomically without maintaining an
    // unbounded queue. Only the caller that entered may release its slot.
    internal void Enter(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int active = Volatile.Read(ref _active);
            if (active >= _limit)
                throw KnowledgeValidation.Unavailable("The local model is busy. Try again shortly; document search remains available.");
            if (Interlocked.CompareExchange(ref _active, active + 1, active) == active)
                return;
        }
    }

    internal void Exit() => Interlocked.Decrement(ref _active);
}
