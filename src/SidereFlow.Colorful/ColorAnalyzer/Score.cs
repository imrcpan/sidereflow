namespace SidereFlow.Colorful.ColorAnalyzer;

internal static class Score
{
    public static double Compute(
        Cluster cluster,
        ColorScoreFactor factor)
    {
        var brightWeight = 1.0 - factor.Bright;
        var score =
            factor.CountPercent * 0.6 +
            factor.Chroma * 0.3 +
            brightWeight * 0.1;
        if (factor.Chroma < 0.05)
        {
            score *= 0.3;
        }
        return score;
    }
}
