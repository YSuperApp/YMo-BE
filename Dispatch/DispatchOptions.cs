namespace YMo_BE.Dispatch;

public sealed class DispatchOptions
{
    public int H3Resolution { get; set; } = 9;
    public int MaxSearchRing { get; set; } = 5;
    public int MaxCandidates { get; set; } = 20;
    public int PresenceLifetimeSeconds { get; set; } = 30;
    public int OfferLifetimeSeconds { get; set; } = 20;
    public int SearchLifetimeSeconds { get; set; } = 180;
    public int SweepSeconds { get; set; } = 3;
    public int MaxPickupSeconds { get; set; } = 1200;
    public int AutoAcceptEtaToleranceSeconds { get; set; } = 60;
    public string RedisConnection { get; set; } = "";
    public string RedisPrefix { get; set; } = "ymo:dispatch:{presence}:";
    public string GoogleRoutesApiKey { get; set; } = "";
    public bool Enabled { get; set; }
}
