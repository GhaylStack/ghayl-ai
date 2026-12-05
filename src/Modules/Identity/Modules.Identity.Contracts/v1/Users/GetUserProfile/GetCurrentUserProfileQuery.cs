using GhaylAI.Modules.Identity.Contracts.DTOs;
using Mediator;

namespace GhaylAI.Modules.Identity.Contracts.v1.Users.GetUserProfile;

public sealed record GetCurrentUserProfileQuery(string UserId) : IQuery<UserDto>;