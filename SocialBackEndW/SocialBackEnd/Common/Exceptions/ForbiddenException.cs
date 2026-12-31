namespace SocialBackEnd.Common.Exceptions;

/// <summary>The user is known but may not do this. Becomes HTTP 403.</summary>
public sealed class ForbiddenException(string message) : AppException(message);
