using Nest;

[ElasticsearchType(RelationName = "chat_message")]
public class ChatMessageElasitcsearch
{
    [Keyword(Name = "id")]
    public string Id { get; set; } = string.Empty;

    [Keyword(Name = "conversation_id")]
    public Guid ConversationId { get; set; }

    [Keyword(Name = "sender_id")]
    public string SenderId { get; set; } = string.Empty;

    [Text(Name = "content", Analyzer = "chat_text")]
    public string Content { get; set; } = string.Empty;

    // Epoch milliseconds: exact round trip to the Cassandra key and no date format to disagree about.
    [Date(Name = "created_at", Format = "epoch_millis")]
    public long CreatedAt { get; set; }

    [Boolean(Name = "is_deleted")]
    public bool IsDeleted { get; set; }
}
