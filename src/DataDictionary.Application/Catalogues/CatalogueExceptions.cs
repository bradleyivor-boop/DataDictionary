namespace DataDictionary.Application.Catalogues;

public sealed class ForbiddenException(string message) : Exception(message);

public sealed class NotFoundException(string message) : Exception(message);

/// <summary>Someone else saved the record first (AC-P1-07). Nothing was overwritten.</summary>
public sealed class ConcurrencyConflictException()
    : Exception("Someone else changed this record after you opened it. Reload it and apply your change again; nothing was overwritten.");

/// <summary>A business rule was broken. The domain's exception translated for the UI and API so they never reference the domain layer.</summary>
public sealed class BusinessRuleException(string ruleId, string message) : Exception(message)
{
    public string RuleId { get; } = ruleId;
}
