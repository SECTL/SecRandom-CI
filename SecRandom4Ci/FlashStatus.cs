namespace SecRandom4Ci;

internal record FlashStatus(bool Ready, string Label, string Hint)
{
    // The host may disable quick draw while still routing roll calls and lotteries here.
    internal bool CanReceiveResults { get; init; } = Ready;
}
