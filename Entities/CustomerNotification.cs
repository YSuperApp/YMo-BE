namespace YMo_BE.Entities;

public sealed class CustomerNotification
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TripId {get;set;}
    public string CustomerIssuer {get;set;}="";
    public string CustomerSubject {get;set;}="";
    public string Kind {get;set;}="";
    public string Title {get;set;}="";
    public string Body {get;set;}="";
    public DateTimeOffset CreatedAt {get;set;}
    public DateTimeOffset ExpiresAt {get;set;}
    public DateTimeOffset? ReadAt {get;set;}
}

public sealed class CustomerPushDevice
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public string CustomerIssuer {get;set;}="";
    public string CustomerSubject {get;set;}="";
    public string Kind {get;set;}="";
    public string Fingerprint {get;set;}="";
    public string Endpoint {get;set;}="";
    public string? P256dh {get;set;}
    public string? Auth {get;set;}
    public bool Active {get;set;}=true;
    public DateTimeOffset RegisteredAt {get;set;}
    public DateTimeOffset ExpiresAt {get;set;}
}

public sealed class CustomerPushDelivery
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid NotificationId {get;set;}
    public Guid DeviceId {get;set;}
    public string Status {get;set;}="pending";
    public int Attempts {get;set;}
    public DateTimeOffset NextAttemptAt {get;set;}
    public string? TicketId {get;set;}
}
