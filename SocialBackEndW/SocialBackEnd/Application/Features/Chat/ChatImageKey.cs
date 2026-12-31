namespace SocialBackEnd.Application.Features.Chat;

/// <summary>
/// Keeps the scan state of a chat image in the key stored with its message: "unchecked:chat/1/a.png", then "chat/1/a.png"
/// or "blocked:chat/1/a.png". Reading a page of messages then needs no extra lookup, and older images count as checked.
/// </summary>
public static class ChatImageKey
{
    private const string Unchecked = "unchecked:";
    private const string Blocked = "blocked:";

    public static string MarkUnchecked(string objectKey) => Unchecked + objectKey;
    public static string MarkBlocked(string objectKey) => Blocked + objectKey;
    public static bool IsUnchecked(string storedKey) => storedKey.StartsWith(Unchecked, StringComparison.Ordinal);
    public static bool IsBlocked(string storedKey) => storedKey.StartsWith(Blocked, StringComparison.Ordinal);

    /// <summary>Returns the key of the file itself. Object keys never contain a colon.</summary>
    public static string ToObjectKey(string storedKey) => storedKey[(storedKey.IndexOf(':') + 1)..];
}
