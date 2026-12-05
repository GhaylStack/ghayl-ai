using Mediator;

namespace GhaylAI.Modules.Identity.Contracts.v1.Users.ForgotPassword;

public class ForgotPasswordCommand : ICommand<string>
{
    public string Email { get; set; } = default!;
}