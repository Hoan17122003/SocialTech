namespace SocialBackEnd.Infrastructure.ClamAv;

public sealed class ClamAvOptions
{
    public const string SectionName = "VirusScan";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 3310;
}
