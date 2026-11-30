namespace TrentoAmodo.Domain.Routing;

/// <summary>
/// Conditions along a street segment, each normalized to [0, 1].
/// </summary>
/// <param name="Lit">Share of the segment near a street lamp.</param>
/// <param name="Shade">Share of the segment near trees.</param>
/// <param name="Noise">Acoustic exposure (0 = quiet, 1 = loud).</param>
/// <param name="Danger">Road incident density (0 = none, 1 = among the worst).</param>
/// <param name="Traffic">Motor traffic, from the road hierarchy (0 = local street, 1 = state/provincial road).</param>
public sealed record SegmentConditions(double Lit, double Shade, double Noise, double Danger, double Traffic);
