namespace SocialBackEnd.Common.Exceptions;

public sealed class TooManyRequestsException : AppException
{
    public TooManyRequestsException(string message = "Bạn thao tác quá nhanh. Vui lòng chờ vài giây rồi thử lại.")
        : base(message)
    {
    }
}
