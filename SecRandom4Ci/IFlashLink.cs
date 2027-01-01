using SecRandom.Integration;

namespace SecRandom4Ci;

internal interface IFlashLink
{
    Task<FlashStatus> ProbeAsync(CancellationToken token);
    Task<bool> SupportsCountAsync(CancellationToken token);
    Task TriggerAsync(int count, CancellationToken token);
}
