using System.Globalization;

namespace TrentoAmodo.Domain.Support;

public enum FeedbackType
{
    TechnicalProblem,
    Suggestion
}

/// <summary>A report or suggestion sent from the app (UC-08). It is not linked to any account or device.</summary>
public class Feedback
{
    public Guid Id { get; set; }
    public FeedbackType Type { get; set; }
    public required string Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public static class FeedbackRules
{
    public const int MaxDescriptionLength = 1000;

    // Length is counted in user-perceived characters, like the app's text field: an emoji counts as one.
    // NUL is rejected because Postgres text columns can't store it.
    public static bool IsValidDescription(string description) =>
        !string.IsNullOrWhiteSpace(description)
        && !description.Contains('\0')
        && new StringInfo(description.Trim()).LengthInTextElements <= MaxDescriptionLength;
}
