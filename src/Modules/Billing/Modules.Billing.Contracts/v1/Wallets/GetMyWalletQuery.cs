using GhaylAI.Modules.Billing.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Billing.Contracts.v1.Wallets;

public sealed record GetMyWalletQuery : IQuery<WalletDto>;
