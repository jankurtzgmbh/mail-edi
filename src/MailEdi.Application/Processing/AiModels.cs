using MailEdi.Application.Ports;

namespace MailEdi.Application.Processing;

/// <summary>
/// The model that reads a freely written mail and the one that checks the finished order against it. Two different
/// models, so that the same mistake is less likely to pass twice. <paramref name="MinProbability"/> is what the checker
/// must reach.
/// </summary>
public sealed record AiModels(IMailAi Reader, IMailAi Checker, double MinProbability);
