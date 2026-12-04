namespace Sudoku.Core;

/// <summary>Home-list status text for one ladder step.</summary>
public static class SudokuLadderStepStatus
{
    /// <summary>
    /// Labels a row so Resume / In progress / Current never disagree.
    /// Incomplete saves win; "Current" is only the campaign pointer when no
    /// incomplete save exists on that step.
    /// </summary>
    public static string Describe(
        bool conquered,
        long bestSeconds,
        bool hasIncompleteSave,
        long incompleteElapsedSeconds,
        bool isPrimaryResume,
        bool isCampaignCurrent)
    {
        if (hasIncompleteSave)
        {
            var elapsed = FormatElapsed(TimeSpan.FromSeconds(Math.Max(0, incompleteElapsedSeconds)));
            return isPrimaryResume
                ? $"Resume · {elapsed}"
                : $"In progress · {elapsed}";
        }

        if (conquered)
        {
            return bestSeconds > 0
                ? $"Cleared · best {FormatElapsed(TimeSpan.FromSeconds(bestSeconds))}"
                : "Cleared";
        }

        if (isCampaignCurrent)
            return "Current";

        return "Open";
    }

    /// <summary>Formats play time the same way the home list and board do.</summary>
    public static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed.TotalHours >= 1)
            return $"{(int)elapsed.TotalHours}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        return $"{elapsed.Minutes}:{elapsed.Seconds:D2}";
    }
}
