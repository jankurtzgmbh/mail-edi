using MailEdi.Application.Ports;

namespace MailEdi.Application.Processing;

/// <summary>What the reading model answered about one mail.</summary>
public sealed record AiAnswers(IReadOnlyDictionary<string, AiAnswer> Answers);
