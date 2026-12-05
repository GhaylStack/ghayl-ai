using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Organizations.Localization;

namespace GhaylAI.Modules.Organizations.Features;

internal static class OrganizationErrors
{
    internal static CustomException Missing() => new CustomException(
        "The requested organization record is unavailable.", (IEnumerable<string>?)null, HttpStatusCode.NotFound)
        .Localized<OrganizationsResources>("Organizations.Missing");

    internal static CustomException Duplicate() => new CustomException(
        "This code or name is already in use.", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
        .Localized<OrganizationsResources>("Organizations.Duplicate");

    internal static CustomException Inactive() => new CustomException(
        "Choose an active unit or parent.", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
        .Localized<OrganizationsResources>("Organizations.Inactive");

    internal static CustomException Cycle() => new CustomException(
        "A unit cannot be placed beneath itself or its descendants.", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
        .Localized<OrganizationsResources>("Organizations.Cycle");

    internal static CustomException Dependencies() => new CustomException(
        "Resolve the active or scheduled dependencies before deactivating this unit.", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
        .Localized<OrganizationsResources>("Organizations.Dependencies");

    internal static CustomException Overlap() => new CustomException(
        "The membership period conflicts with an existing assignment.", (IEnumerable<string>?)null, HttpStatusCode.Conflict)
        .Localized<OrganizationsResources>("Organizations.Overlap");

}
