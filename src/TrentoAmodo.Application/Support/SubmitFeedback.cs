using TrentoAmodo.Domain.Support;

namespace TrentoAmodo.Application.Support;

public interface IFeedbackStore
{
    Task AddAsync(Feedback feedback, CancellationToken ct);
}

public class SubmitFeedbackHandler(IFeedbackStore store, TimeProvider clock)
{
    /// <summary>Returns false, saving nothing, when the description is not valid.</summary>
    public async Task<bool> HandleAsync(FeedbackType type, string description, CancellationToken ct)
    {
        if (!FeedbackRules.IsValidDescription(description)) return false;

        await store.AddAsync(new Feedback
        {
            Id = Guid.NewGuid(),
            Type = type,
            Description = description.Trim(),
            CreatedAt = clock.GetUtcNow()
        }, ct);
        return true;
    }
}
