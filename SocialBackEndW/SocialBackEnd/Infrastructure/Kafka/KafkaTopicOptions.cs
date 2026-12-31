namespace SocialBackEnd.Infrastructure.Kafka;

// Nhóm tên topic Kafka để cấu hình tập trung và tránh hard-code ở nhiều nơi.
public sealed class KafkaTopicOptions
{
    // Topic dành cho các event cần gửi notification/email.
    public string Notification { get; set; } = "socialtech.notifications";

    // Topic dành cho các domain event phát sinh từ nghiệp vụ chính.
    public string DomainEvents { get; set; } = "socialtech.domain-events";

    public string CommentCreate { set; get; } = "socialTech.comment-create-event";
    public string ChatMessageSent { set; get; } = "socialTech.chat-message-sent-event";

    // Records that could not be handled. Someone has to look at them; nothing consumes this topic.
    public string DeadLetter { get; set; } = "socialtech.dead-letter";

    // Work that takes seconds per record: content checks and mass emails. Has its own consumer.
    public string Background { get; set; } = "socialtech.background";
}
