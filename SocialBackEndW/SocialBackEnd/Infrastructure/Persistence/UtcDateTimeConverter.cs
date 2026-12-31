using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SocialBackEnd.Infrastructure.Persistence;

/// <summary>
/// Every time in the database is UTC, but MySQL returns it without saying so. JSON then lacks the "Z" and browsers show
/// UTC as local time, seven hours early in Vietnam.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(x => x, x => DateTime.SpecifyKind(x, DateTimeKind.Utc));
