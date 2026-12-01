namespace Drift;

/// <summary>
/// A tab's page as it last looked, and where: shown, faded, while the tab loads it again after being unloaded
/// (LastLooks.cs). It outlives the tab's engine; it's kept in memory only, while Drift runs.
/// </summary>
public sealed record LastLook(byte[] Picture, string Url)
{
    /// <summary>Its picture, if it was taken on the page the tab's about to load.</summary>
    public byte[]? At(string? url) => url is not null && url == Url ? Picture : null;
}
