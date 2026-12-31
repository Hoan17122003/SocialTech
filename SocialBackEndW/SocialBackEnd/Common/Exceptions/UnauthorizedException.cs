namespace SocialBackEnd.Common.Exceptions;

/// <summary>The caller did not prove who they are, for example with an expired session. Becomes HTTP 401.</summary>
public sealed class UnauthorizedException(string message) : AppException(message);
