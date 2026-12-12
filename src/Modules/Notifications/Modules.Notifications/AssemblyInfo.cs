using System.Runtime.CompilerServices;
using GhaylAI.Framework.Web.Modules;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Notifications.NotificationsModule), 750)]
[assembly: InternalsVisibleTo("Notifications.Tests")]
[assembly: InternalsVisibleTo("Integration.Tests")]
