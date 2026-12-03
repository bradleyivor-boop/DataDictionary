namespace DataDictionary.Domain.Common;

/// <summary>A business rule was broken. Carries the rule ID so the UI and API can show it beside the message (AC-P1-06).</summary>
public sealed class RuleViolationException : Exception
{
    public RuleViolationException(string ruleId, string message)
        : base($"{ruleId}: {message}")
    {
        RuleId = ruleId;
    }

    public string RuleId { get; }
}
