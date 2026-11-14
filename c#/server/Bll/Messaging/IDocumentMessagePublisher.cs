using Models.Messaging;

namespace Bll.@new.Messaging;

// Abstraktion, über die der Dokument-Service Hintergrundaufträge verschicken kann.
public interface IDocumentMessagePublisher
{
    Task PublishAsync(ProcessDocumentMessage message);
}
