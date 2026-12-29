using System;

namespace Domain.Client;

public class ClientEvent
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public string Kind { get; set; }
    public string Detail { get; set; }
    public DateTimeOffset? ResumeAt { get; set; }
}
