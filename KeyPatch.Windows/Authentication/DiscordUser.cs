namespace KeyPatch.Windows.Authentication;

public sealed record DiscordUser(
    string Id,
    string Username,
    string DisplayName,
    string? AvatarUrl);
