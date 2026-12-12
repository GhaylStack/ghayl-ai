using GhaylAI.Framework.Web.Modules;
using System.Runtime.CompilerServices;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Identity.IdentityModule), 100)]
[assembly: InternalsVisibleTo("Identity.Tests")]
[assembly: InternalsVisibleTo("Integration.Tests")]