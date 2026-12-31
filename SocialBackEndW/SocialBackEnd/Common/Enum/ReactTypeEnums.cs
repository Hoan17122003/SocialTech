using System.Text.Json.Serialization;

namespace SocialBackEnd.Common.Enum
{
    // By name in JSON, so the order here is no contract with the clients.
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReactTypeEnums
    {
        Like,
        Love,
        Haha,
        Sad,
        Angry,
        Wow,
        Conguration,
        Care,
        Dislike
    }
}
