using Sudoku.App;
using Sudoku.Storage;

namespace Sudoku.App.Tests;

public sealed class SudokuGameServiceHomeTests
{
    [Test]
    public async Task Align_moves_campaign_pointer_to_newest_incomplete_save()
    {
        var root = CreateRoot();
        try
        {
            using var store = new SudokuSaveStore(root);
            var progress = new SudokuProgressStore(root);
            progress.EnsureUnlockedThrough(69);
            progress.SetCurrentLadderNumber(2, 69);

            var game = new SudokuGameService(store, progress);
            game.StartLadder(7);
            await game.SaveAsync("seven");
            await Task.Delay(1100);
            game.StartLadder(69);
            await game.SaveAsync("sixty-nine");

            game.AlignCampaignPointerWithPrimaryActive();

            var primary = game.TryGetPrimaryActiveGame();
            await Assert.That(primary).IsNotNull();
            await Assert.That(primary!.Value.Step.Number).IsEqualTo(69);
            await Assert.That(game.Progress.CurrentLadderNumber).IsEqualTo(69);

            var incomplete = game.IncompleteSavesByLadderNumber();
            await Assert.That(incomplete.ContainsKey(7)).IsTrue();
            await Assert.That(incomplete.ContainsKey(69)).IsTrue();
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Test]
    public async Task Primary_active_is_most_recently_saved_incomplete()
    {
        var root = CreateRoot();
        try
        {
            using var store = new SudokuSaveStore(root);
            var progress = new SudokuProgressStore(root);
            progress.EnsureUnlockedThrough(10);

            var game = new SudokuGameService(store, progress);
            game.StartLadder(3);
            await game.SaveAsync("three");
            await Task.Delay(1100);
            game.StartLadder(8);
            await game.SaveAsync("eight");

            var primary = game.TryGetPrimaryActiveGame();
            await Assert.That(primary).IsNotNull();
            await Assert.That(primary!.Value.Step.Number).IsEqualTo(8);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    private static string CreateRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "novolis-sudoku-app-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteRoot(string root)
    {
        try
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
        catch
        {
            // best-effort cleanup for temp fixtures
        }
    }
}
