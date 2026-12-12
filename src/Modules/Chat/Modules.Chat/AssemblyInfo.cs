using System.Runtime.CompilerServices;
using GhaylAI.Framework.Web.Modules;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Chat.ChatModule), 800)]
[assembly: InternalsVisibleTo("Chat.Tests")]
[assembly: InternalsVisibleTo("Integration.Tests")]
