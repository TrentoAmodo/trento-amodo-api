using TrentoAmodo.Domain.Geography;
using TrentoAmodo.Domain.Routing;

namespace TrentoAmodo.Application.Routing;

/// <summary>Request to plan a walking route.</summary>
public sealed record PlanRouteCommand(GeoPoint Origin, GeoPoint Destination, RouteOptions Options);

/// <summary>One of the routes proposed to the user.</summary>
/// <param name="Kind">Why it is proposed.</param>
/// <param name="Focus">For <see cref="AlternativeKind.SinglePreference"/>, the preference it favors.</param>
/// <param name="Route">The route itself.</param>
/// <param name="Assessments">How well it satisfies each preference (all of them, selected or not).</param>
/// <param name="Warnings">Selected preferences it can't fully honor, or data gaps.</param>
/// <param name="ExtraDuration">Extra walking time compared to the fastest route (zero for the fastest).</param>
/// <param name="ExtraMeters">Extra distance compared to the fastest route (can be negative).</param>
public sealed record PlannedRoute(
    AlternativeKind Kind,
    RoutePreference? Focus,
    Route Route,
    IReadOnlyList<PreferenceAssessment> Assessments,
    IReadOnlyList<RouteWarning> Warnings,
    TimeSpan ExtraDuration,
    double ExtraMeters)
{
    public bool IsSuggested => Kind == AlternativeKind.Suggested;
}

/// <summary>Outcome of <see cref="PlanRouteHandler"/>.</summary>
public abstract record PlanRouteResult
{
    private PlanRouteResult()
    {
    }

    /// <summary>Up to <see cref="RouteAlternatives.MaxRoutes"/> distinct routes, the suggested one first.</summary>
    public sealed record Found(IReadOnlyList<PlannedRoute> Routes) : PlanRouteResult;

    /// <summary>Origin and/or destination lie outside the area the service covers.</summary>
    public sealed record OutsideServiceArea(bool OriginOutside, bool DestinationOutside) : PlanRouteResult;

    /// <summary>No walkable path connects the two points.</summary>
    public sealed record NoRouteFound : PlanRouteResult;
}

/// <summary>
/// Use case: plan a walking route that honors the user's options, with a few distinct alternatives to
/// compare against (including the fastest one).
/// </summary>
public sealed class PlanRouteHandler(IPathFinder pathFinder)
{
    public async Task<PlanRouteResult> HandleAsync(PlanRouteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var area = ServiceArea.Trento;
        var originOutside = !area.Contains(command.Origin);
        var destinationOutside = !area.Contains(command.Destination);
        if (originOutside || destinationOutside)
            return new PlanRouteResult.OutsideServiceArea(originOutside, destinationOutside);

        var computed = new List<(AlternativeCandidate Candidate, Route Route)>();
        foreach (var candidate in RouteAlternatives.CandidatesFor(command.Options))
        {
            var segments = await pathFinder.FindPathAsync(
                command.Origin, command.Destination, CostWeightPolicy.From(candidate.Options), cancellationToken);
            if (segments.Count > 0)
                computed.Add((candidate, Route.FromSegments(segments)));
        }

        var suggested = computed.FirstOrDefault(c => c.Candidate.Kind == AlternativeKind.Suggested);
        if (suggested.Route is null)
            return new PlanRouteResult.NoRouteFound();

        var fastest = computed.FirstOrDefault(c => c.Candidate.Kind == AlternativeKind.Fastest).Route ?? suggested.Route;

        var selected = new List<(AlternativeCandidate Candidate, Route Route)> { suggested };
        foreach (var alternative in computed.Where(c => c.Candidate.Kind != AlternativeKind.Suggested))
        {
            if (selected.Count == RouteAlternatives.MaxRoutes)
                break;
            if (!selected.Any(s => s.Route.IsSimilarTo(alternative.Route)))
                selected.Add(alternative);
        }

        var routes = selected
            .Select(s => new PlannedRoute(
                s.Candidate.Kind,
                s.Candidate.Focus,
                s.Route,
                RouteAssessment.AssessAll(s.Route),
                RouteAssessment.WarningsFor(s.Route, s.Candidate.Options),
                s.Route.Duration - fastest.Duration,
                s.Route.LengthMeters - fastest.LengthMeters))
            .ToList();

        return new PlanRouteResult.Found(routes);
    }
}
