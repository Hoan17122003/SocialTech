namespace SocialBackEnd.Common.Exceptions;

/// <summary>
/// A server we depend on is down, so nothing is wrong with the request itself.
/// The Kafka consumer waits and tries the same record again instead of giving it up.
/// </summary>
public sealed class ServiceUnavailableException(string message) : AppException(message);
