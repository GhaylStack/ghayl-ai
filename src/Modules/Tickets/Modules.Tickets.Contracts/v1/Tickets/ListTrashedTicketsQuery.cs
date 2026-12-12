using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Tickets.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Tickets.Contracts.v1.Tickets;

public sealed record ListTrashedTicketsQuery(int PageNumber = 1, int PageSize = 20)
    : IQuery<PagedResponse<TicketDto>>;
