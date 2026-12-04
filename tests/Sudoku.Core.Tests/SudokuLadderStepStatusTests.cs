using Sudoku.Core;

namespace Sudoku.Core.Tests;

public sealed class SudokuLadderStepStatusTests
{
    [Test]
    public async Task Primary_incomplete_is_resume_not_current()
    {
        var text = SudokuLadderStepStatus.Describe(
            conquered: false,
            bestSeconds: 0,
            hasIncompleteSave: true,
            incompleteElapsedSeconds: 2,
            isPrimaryResume: true,
            isCampaignCurrent: true);

        await Assert.That(text).IsEqualTo("Resume · 0:02");
    }

    [Test]
    public async Task Secondary_incomplete_stays_in_progress()
    {
        var text = SudokuLadderStepStatus.Describe(
            conquered: false,
            bestSeconds: 0,
            hasIncompleteSave: true,
            incompleteElapsedSeconds: 1,
            isPrimaryResume: false,
            isCampaignCurrent: false);

        await Assert.That(text).IsEqualTo("In progress · 0:01");
    }

    [Test]
    public async Task Campaign_pointer_without_save_is_current()
    {
        var text = SudokuLadderStepStatus.Describe(
            conquered: false,
            bestSeconds: 0,
            hasIncompleteSave: false,
            incompleteElapsedSeconds: 0,
            isPrimaryResume: false,
            isCampaignCurrent: true);

        await Assert.That(text).IsEqualTo("Current");
    }

    [Test]
    public async Task Stale_campaign_pointer_is_open_when_not_current()
    {
        var text = SudokuLadderStepStatus.Describe(
            conquered: false,
            bestSeconds: 0,
            hasIncompleteSave: false,
            incompleteElapsedSeconds: 0,
            isPrimaryResume: false,
            isCampaignCurrent: false);

        await Assert.That(text).IsEqualTo("Open");
    }

    [Test]
    public async Task Cleared_keeps_best_time()
    {
        var text = SudokuLadderStepStatus.Describe(
            conquered: true,
            bestSeconds: 599,
            hasIncompleteSave: false,
            incompleteElapsedSeconds: 0,
            isPrimaryResume: false,
            isCampaignCurrent: false);

        await Assert.That(text).IsEqualTo("Cleared · best 9:59");
    }
}
