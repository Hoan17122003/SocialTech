using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Security;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.DTOs.User;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.Domain.Entities;

namespace SocialBackEnd.Application.Features.Users.Commands;

public sealed record CreateUserCommand(RequestCreateAccount Request);

public sealed class CreateUserHandler(
    IUserRepository users, IPasswordHashService passwords, IEventOutbox outbox, IUnitOfWork unitOfWork) : ICommandHandler<CreateUserCommand, Unit>
{
    /// <summary>Creates an account and requests the welcome email.</summary>
    /// <exception cref="ConflicException">The username or email is taken.</exception>
    public async Task<Unit> HandleAsync(CreateUserCommand command, CancellationToken cancellationToken = default)
    {
        var request = command.Request;
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.DisplayName) || string.IsNullOrWhiteSpace(request.Email))
            throw new ValidationException("Username, tên hiển thị và email là bắt buộc.");

        var user = new User
        {
            Username = request.Username.Trim(),
            DisplayName = request.DisplayName.Trim(),
            Email = request.Email.Trim(),
            PublicId = Guid.NewGuid()
        };
        if (await users.IsTakenAsync(user.Email, user.Username, cancellationToken))
            throw new ConflicException("Username hoặc email đã tồn tại trong hệ thống");
        user.PasswordHash = passwords.HashPassword(request.Password);

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            await users.AddAsync(user, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            // Through the outbox: with Kafka down, the account is still created and the email follows later.
            outbox.Add(user.Id, new WelcomeEmailRequestedIntegrationEvent(user.Email, user.Username, $"https://yourapp.com/verify?userId={user.Id}"));
        }, cancellationToken);
        return default;
    }
}
