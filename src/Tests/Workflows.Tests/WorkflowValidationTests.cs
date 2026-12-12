using GhaylAI.Modules.Workflows.Contracts.v1;
using GhaylAI.Modules.Workflows.Features.v1.ActOnWorkflow;
using GhaylAI.Modules.Workflows.Features.v1.SaveWorkflowVersion;
using Shouldly;
using Xunit;

namespace Workflows.Tests;

public sealed class WorkflowValidationTests
{
    [Theory]
    [InlineData("Skip", 1)]
    [InlineData("Approve", 0)]
    public void Invalid_action_or_revision_is_rejected(string action, int revision) =>
        new ActOnWorkflowCommandValidator().Validate(new ActOnWorkflowCommand(Guid.NewGuid(), revision, action, null, null)).IsValid.ShouldBeFalse();

    [Fact]
    public void Path_requires_an_ordered_step_with_a_supported_assignee()
    {
        var validator = new SaveWorkflowVersionCommandValidator();
        var command = new SaveWorkflowVersionCommand(null, Guid.NewGuid(), "Review", true, []);
        validator.Validate(command).IsValid.ShouldBeFalse();
        validator.Validate(command with { Steps = [new ApprovalStep("Review", "Unknown", Guid.NewGuid())] }).IsValid.ShouldBeFalse();
        validator.Validate(command with { Steps = [new ApprovalStep("Review", "Role", Guid.NewGuid())] }).IsValid.ShouldBeTrue();
    }
}
