using System.Runtime.CompilerServices;
using GhaylAI.Framework.Web.Modules;

[assembly: FshModule(typeof(GhaylAI.Modules.Notifications.NotificationsModule), 750)]
[assembly: InternalsVisibleTo("Notifications.Tests")]
[assembly: InternalsVisibleTo("Integration.Tests")]
