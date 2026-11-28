namespace Models.Messaging;

// Verbindungsdaten und Warteschlangenname für RabbitMQ.
public class RabbitMqOptions
{
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "dsmuser";
    public string Password { get; set; } = "dsmpassword";
    public string QueueName { get; set; } = "ocr-jobs";
    public string ResultQueueName { get; set; } = "ocr-results";
    public string ResultExchangeName { get; set; } = "ocr-completed";
    public string SummaryQueueName { get; set; } = "summary-jobs";
}
