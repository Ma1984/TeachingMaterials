using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Threading;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Services;
using TeachingMaterials.App.ViewModels;
using TeachingMaterials.App.Views;
using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Localization;
using TeachingMaterials.Core.Model;
using TeachingMaterials.Core.Settings;
using TeachingMaterials.Core.Tests;

namespace TeachingMaterials.App.Tests;

public sealed class MainWindowTests
{
    /// <summary>A folder like a teacher's Google Drive: levels, types, a Google link, a broken file.</summary>
    private static void FillMaterials(TempFolder folder)
    {
        folder.Docx("English/B1/Grammar/Past simple test.docx", ["Past simple test", "Name: ________ Class: ____", "1. Complete the sentences with the past simple. (10 points)", "Yesterday I ___ (go) to school.", "2. Choose the correct form. (5 points)", "Total: __/15"]);
        folder.Docx("English/A1/My family - reading.docx", Samples.A1.Split('\n'), title: "My Family");
        folder.Pptx("English/A2/Animals bingo.pptx", ["Animals bingo", "Play in groups. The teacher calls out an animal: dog, cat, horse, cow, pig, sheep, lion, tiger, elephant, monkey.", "Cross out the picture. The winner shouts BINGO!"]);
        folder.Docx("English/Reading/Education system in the UK.docx", ["The education system in the UK", "Children start primary school at five. Pupils study subjects such as maths, history and science. Students take exams at sixteen and many go to college or university. Every school has a headteacher and a timetable. Discuss in pairs: how is the education system in your country different?"]);
        folder.Docx("English/Upper-intermediate/Social media essay.docx", Samples.B2.Split('\n'));
        folder.File("English/Advanced/Paradox of choice.txt", Samples.C1);
        folder.File("English/Christmas/Christmas quiz.gdoc", """{"doc_id":"1AbCdEfGhIjKlMnOpQrStUv"}""");
        folder.File("English/Songs/Halloween song lyrics.txt", "Halloween song\nChorus: Trick or treat, smell my feet!\nVerse 1: A witch, a ghost, a pumpkin and a bat.\nSing along with the class!");
        folder.File("English/B2/broken worksheet.docx", "not a real docx");
        folder.Odt("Čeština/pokyny.odt", ["Toto je pracovní list pro žáky. Přečtěte si text a odpovězte na otázky, které jsou pod ním."]);
    }

    private static (MainWindowViewModel Vm, MainWindow Window) Create(TempFolder data, IUiServices? ui = null)
    {
        var vm = new MainWindowViewModel(ui, new SettingsStore(Path.Combine(data.Path, "settings.json")), new CatalogStore(Path.Combine(data.Path, "catalogs")));
        var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
        window.Show();
        return (vm, window);
    }

    private static async Task SearchDone(MainWindowViewModel vm)
    {
        if (vm.LastSearch is { } search)
        {
            await search;
        }

        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task Opens_folder_analyzes_and_filters()
    {
        return Ui.RunAsync(async () =>
        {
            Loc.Instance.SetCulture(UiLanguage.English);
            using var materials = new TempFolder();
            using var data = new TempFolder();
            FillMaterials(materials);
            var (vm, window) = Create(data);

            await vm.OpenRootAsync(materials.Path);
            await SearchDone(vm);

            Assert.Equal(10, vm.Results.Count);
            Assert.Contains(vm.Results, r => r.FileName == "Past simple test.docx" && r.LevelText == "B1");
            Assert.True(File.Exists(vm.CatalogFilePath));

            // Level chip B1 + type facet "Test".
            vm.LevelFacet.Items.Single(i => i.Key is CefrLevel.B1).IsChecked = true;
            await SearchDone(vm);
            vm.TypeFacet.Items.Single(i => i.Key is MaterialType.Test).IsChecked = true;
            await SearchDone(vm);
            Assert.Equal(["Past simple test.docx"], vm.Results.Select(r => r.FileName));
            Screenshots.Save(window, "filtered.png");

            vm.ClearFiltersCommand.Execute(null);
            vm.SearchText = "education system";
            vm.Refresh();
            await SearchDone(vm);
            Assert.Equal("Education system in the UK.docx", vm.Results[0].FileName);
            Screenshots.Save(window, "main-light.png");
            window.Close();
        });
    }

    [Fact]
    public Task Edits_are_saved_and_survive_a_restart()
    {
        return Ui.RunAsync(async () =>
        {
            Loc.Instance.SetCulture(UiLanguage.English);
            using var materials = new TempFolder();
            using var data = new TempFolder();
            FillMaterials(materials);
            var (vm, window) = Create(data);
            await vm.OpenRootAsync(materials.Path);
            await SearchDone(vm);

            vm.SelectedResult = vm.Results.Single(r => r.FileName == "Animals bingo.pptx");
            vm.Detail.SelectedLevel = vm.Detail.LevelChoices.Single(c => c.Level == CefrLevel.A1);
            vm.Detail.TagsText = "Year 3, favourite";
            vm.SaveNow();
            window.Close();

            var (again, window2) = Create(data);
            await again.StartAsync();
            await SearchDone(again);
            var bingo = again.Results.Single(r => r.FileName == "Animals bingo.pptx");
            Assert.Equal("A1", bingo.LevelText);
            Assert.Contains("favourite", bingo.Entry.Edits.Tags);
            Assert.Contains(again.TagFacet.Items, i => (string?)i.Key == "Year 3");
            window2.Close();
        });
    }

    [Fact]
    public Task Detail_panel_explains_and_remembers_sections()
    {
        return Ui.RunAsync(async () =>
        {
            Loc.Instance.SetCulture(UiLanguage.English);
            using var materials = new TempFolder();
            using var data = new TempFolder();
            FillMaterials(materials);
            var (vm, window) = Create(data);
            await vm.OpenRootAsync(materials.Path);
            await SearchDone(vm);

            vm.SelectedResult = vm.Results.Single(r => r.FileName == "Past simple test.docx");
            Assert.Contains("B1", vm.Detail.LevelExplanation, StringComparison.Ordinal);
            Assert.Contains(vm.Detail.TypeChips, c => c.Label == "Test / quiz");
            Assert.Contains(vm.Detail.TopicChips, c => c.Label == "Past simple");
            Assert.NotEmpty(vm.Detail.WhyItems);
            Assert.Contains(vm.SelectedResult.Chips, c => c.Kind == ChipKind.Type);

            Assert.True(vm.Detail.LevelExpanded);
            vm.Detail.LevelExpanded = false;
            Assert.Contains("level", vm.Settings.CollapsedSections);
            vm.SaveNow();
            window.Close();

            var (again, window2) = Create(data);
            Assert.False(again.Detail.LevelExpanded);
            Assert.False(again.Detail.WhyExpanded);
            Assert.True(again.Detail.OverviewExpanded);
            window2.Close();
        });
    }

    [Fact]
    public Task Screenshots_in_every_theme_and_czech()
    {
        return Ui.RunAsync(async () =>
        {
            using var materials = new TempFolder();
            using var data = new TempFolder();
            FillMaterials(materials);
            var (vm, window) = Create(data);
            await vm.OpenRootAsync(materials.Path);
            await SearchDone(vm);
            vm.SelectedResult = vm.Results.Single(r => r.FileName == "Social media essay.docx");
            foreach (var theme in new[] { AppTheme.Dark, AppTheme.Grey, AppTheme.Light })
            {
                vm.Settings.Theme = theme;
                vm.ApplyAppearance();
                Dispatcher.UIThread.RunJobs();
                Screenshots.Save(window, $"theme-{theme}.png");
            }

            vm.Settings.Language = AppLanguage.Czech;
            vm.ApplyAppearance();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Filtry", Loc.Instance["Filters"]);
            Screenshots.Save(window, "czech.png");
            vm.Settings.Language = AppLanguage.English;
            vm.ApplyAppearance();
            window.Close();
        });
    }

    [Fact]
    public Task Welcome_when_no_folder()
    {
        return Ui.RunAsync(() =>
        {
            Loc.Instance.SetCulture(UiLanguage.English);
            using var data = new TempFolder();
            var (vm, window) = Create(data);
            Assert.True(vm.ShowWelcome);
            Dispatcher.UIThread.RunJobs();
            Screenshots.Save(window, "welcome.png");
            window.Close();
        });
    }

    [Fact]
    public void Every_text_key_exists_in_both_languages()
    {
        var root = FindRepoRoot();
        var app = Path.Combine(root, "src", "TeachingMaterials.App");
        var english = Keys(Path.Combine(app, "Localization", "Strings.resx"));
        var czech = Keys(Path.Combine(app, "Localization", "Strings.cs.resx"));
        Assert.Equal(english.Order(), czech.Order());
        var used = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(app, "*.axaml", SearchOption.AllDirectories))
        {
            used.UnionWith(Regex.Matches(File.ReadAllText(file), @"\{l:Tr (\w+)\}").Select(m => m.Groups[1].Value));
        }

        foreach (var file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            used.UnionWith(Regex.Matches(text, @"Loc\.(?:Instance\[""(\w+)""\]|Format\(""(\w+)"")").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
            used.UnionWith(Regex.Matches(text, @"new FacetGroupViewModel\(""(\w+)""").Select(m => m.Groups[1].Value));
        }

        Assert.Empty(used.Except(english));
    }

    private static HashSet<string> Keys(string resx)
    {
        return [.. XDocument.Load(resx).Root!.Elements("data").Select(e => (string)e.Attribute("name")!)];
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "TeachingMaterials.slnx")))
        {
            dir = Path.GetDirectoryName(dir)!;
        }

        return dir;
    }
}
