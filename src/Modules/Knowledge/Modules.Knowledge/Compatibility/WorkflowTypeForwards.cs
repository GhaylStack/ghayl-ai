#nullable enable

using System.Runtime.CompilerServices;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Services;

[assembly: TypeForwardedTo(typeof(DocumentDto))]
[assembly: TypeForwardedTo(typeof(SectionDto))]
[assembly: TypeForwardedTo(typeof(DocumentDetailDto))]
[assembly: TypeForwardedTo(typeof(SearchRequest))]
[assembly: TypeForwardedTo(typeof(CitationDto))]
[assembly: TypeForwardedTo(typeof(AskRequest))]
[assembly: TypeForwardedTo(typeof(AnswerDto))]
[assembly: TypeForwardedTo(typeof(ConversationMessageDto))]
[assembly: TypeForwardedTo(typeof(ConversationDetailDto))]
[assembly: TypeForwardedTo(typeof(IKnowledgeRetriever))]
