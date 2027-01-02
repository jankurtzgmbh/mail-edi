using MailEdi.Application.Ports;

namespace MailEdi.Application.Processing;

/// <summary>What the model answered about one mail, and the probability from which an answer counts.</summary>
public sealed record AiAnswers(IReadOnlyDictionary<string, AiAnswer> Answers, double MinProbability);
