namespace SocialBackEnd.Common.Events;

/// <summary>Carries no link: this event is stored in the outbox and in Kafka, and the link is a secret.</summary>
public sealed record EmailVerificationRequestedIntegrationEvent(int UserId);
