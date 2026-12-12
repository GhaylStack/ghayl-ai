using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Framework.Web.Realtime;
using GhaylAI.Modules.Notifications.Data;
using GhaylAI.Modules.Notifications.Domain;
using GhaylAI.Modules.Workflows.Contracts.Events;
using Microsoft.AspNetCore.SignalR;

namespace GhaylAI.Modules.Notifications.IntegrationEventHandlers;

public sealed class WorkflowNotificationEventHandler(NotificationsDbContext db, IHubContext<AppHub> hub, IMobileNotificationDelivery? push = null)
    : IIntegrationEventHandler<WorkflowNotificationEvent>
{
    public async Task HandleAsync(WorkflowNotificationEvent @event, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(@event);
        var item = Notification.Create(@event.RecipientId.ToString(), "workflow.decision", "Workflow request updated",
            @event.Action, $"/workflows/requests/{@event.RequestId}", @event.Source,
            new { @event.RequestId, @event.Action, @event.Revision }, @event.Id);
        await NotificationDelivery.DeliverAsync(db, hub, @event.TenantId, item, ct, push).ConfigureAwait(false);
    }
}
