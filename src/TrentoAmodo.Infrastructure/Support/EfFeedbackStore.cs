using TrentoAmodo.Application.Support;
using TrentoAmodo.Domain.Support;
using TrentoAmodo.Infrastructure.Persistence;

namespace TrentoAmodo.Infrastructure.Support;

public class EfFeedbackStore(AppDbContext db) : IFeedbackStore
{
    public async Task AddAsync(Feedback feedback, CancellationToken ct)
    {
        db.Feedback.Add(feedback);
        await db.SaveChangesAsync(ct);
    }
}
