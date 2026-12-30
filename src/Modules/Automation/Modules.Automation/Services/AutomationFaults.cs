#nullable enable

using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Automation.Localization;

namespace GhaylAI.Modules.Automation.Services;

internal static class AutomationFaults
{
    internal static CustomException InvalidText() =>
        new CustomException("automation_invalid_text", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_invalid_text");

    internal static CustomException RevisionChanged() =>
        new CustomException("automation_revision_changed", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_revision_changed");

    internal static CustomException InvalidRunKey() =>
        new CustomException("automation_invalid_run_key", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_invalid_run_key");

    internal static CustomException PreviewChanged() =>
        new CustomException("automation_preview_changed", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_preview_changed");

    internal static CustomException RunNotRunning() =>
        new CustomException("automation_run_not_running", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_run_not_running");

    internal static CustomException WorkflowRunning() =>
        new CustomException("automation_workflow_running", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_workflow_running");

    internal static CustomException Busy() =>
        new CustomException("automation_busy", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_busy");

    internal static CustomException PreviousSourceMissing() =>
        new CustomException("automation_previous_source_missing", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_previous_source_missing");

    internal static CustomException StepLimit() =>
        new CustomException("automation_step_limit", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_step_limit");

    internal static CustomException InvalidStep() =>
        new CustomException("automation_invalid_step", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_invalid_step");

    internal static CustomException SourceUnavailable() =>
        new CustomException("automation_source_unavailable", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_unavailable");

    internal static CustomException SourceEntryLimit() =>
        new CustomException("automation_source_entry_limit", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_entry_limit");

    internal static CustomException SourcePathRejected() =>
        new CustomException("automation_source_path_rejected", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_path_rejected");

    internal static CustomException SourceDepthLimit() =>
        new CustomException("automation_source_depth_limit", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_depth_limit");

    // A repeated path in the input is invalid. A collision with saved state is a conflict.
    internal static CustomException DuplicateSourceEntry() =>
        new CustomException("automation_source_duplicate_path", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_duplicate_path");

    internal static CustomException DuplicateSavedPath() =>
        new CustomException("automation_source_duplicate_path", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_source_duplicate_path");

    internal static CustomException SourceFileSize() =>
        new CustomException("automation_source_file_size", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_file_size");

    internal static CustomException SourceSizeLimit() =>
        new CustomException("automation_source_size_limit", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_size_limit");

    internal static CustomException SourceChanged() =>
        new CustomException("automation_source_changed", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_source_changed");

    internal static CustomException SourceLinkRejected() =>
        new CustomException("automation_source_link_rejected", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_source_link_rejected");

    internal static CustomException ConnectorScopeImmutable() =>
        new CustomException("automation_connector_scope_immutable", [], HttpStatusCode.BadRequest)
            .Localized<AutomationResources>("automation_connector_scope_immutable");

    internal static CustomException ConnectorExists() =>
        new CustomException("automation_connector_exists", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_connector_exists");

    internal static CustomException ConnectorRunning() =>
        new CustomException("automation_connector_running", [], HttpStatusCode.Conflict)
            .Localized<AutomationResources>("automation_connector_running");
}
