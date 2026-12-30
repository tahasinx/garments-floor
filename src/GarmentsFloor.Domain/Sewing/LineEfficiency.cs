namespace GarmentsFloor.Domain.Sewing;

public static class LineEfficiency
{
    /// <summary>
    /// Minutes of standard work produced, divided by minutes people were there to work. Time lost to a stopped
    /// line stays in the figure; <see cref="WithoutStoppages"/> shows how the line did while it could run.
    /// </summary>
    public static decimal Overall(int pieces, decimal smv, int operators, decimal minutes) =>
        operators * minutes <= 0 ? 0 : pieces * smv / (operators * minutes);

    public static decimal WithoutStoppages(int pieces, decimal smv, int operators, decimal minutes, decimal stoppedMinutes) =>
        Overall(pieces, smv, operators, minutes - Math.Clamp(stoppedMinutes, 0, minutes));

    /// <summary>The whole pieces a line should have finished by now. A part piece is not a piece.</summary>
    public static int TargetSoFar(decimal smv, int operators, decimal targetEfficiency, decimal minutesWorked) =>
        smv <= 0 ? 0 : (int)Math.Floor(operators * Math.Max(0, minutesWorked) * targetEfficiency / smv);
}
