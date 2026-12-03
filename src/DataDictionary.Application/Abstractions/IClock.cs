namespace DataDictionary.Application.Abstractions;

/// <summary>Source of UTC time. The only way application code obtains the current time (D-21).</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
