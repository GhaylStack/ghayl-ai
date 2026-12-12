using GhaylAI.Modules.Billing.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Billing.Contracts.v1.Plans;

public sealed record GetPlansQuery(bool IncludeInactive = false) : IQuery<IReadOnlyList<BillingPlanDto>>;
