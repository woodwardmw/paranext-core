using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Xml.Linq;
using Paranext.DataProvider.Checks;
using Paranext.DataProvider.Projects;
using Paratext.Checks;
using Paratext.Data.Checking;
using Paratext.Data.Users;
using TestParanextDataProvider.Projects;

namespace TestParanextDataProvider.Checks;

/// <summary>
/// Every project setting that <c>setInventoryItemStatus</c> writes, for every inventory and text
/// type, is one that <c>setSetting</c> refuses from an Observer or a user with no role. The
/// settings are found by watching what <c>setInventoryItemStatus</c> itself writes, so an
/// inventory whose lists the project setting setter doesn't gate fails here. Runs against an
/// on-disk copy of the bundled sample project.
/// </summary>
[ExcludeFromCodeCoverage]
[TestFixture]
internal class InventoryStatusListsGatedTests
{
    private const string InventoryPrefix = "object:platformScripture.inventoryDataProvider-data";

    private static IEnumerable<TestCaseData> InventoriesAndTextTypes() =>
        InventoryFactory
            .GetAvailableInventoryIds()
            .SelectMany(inventoryId =>
                new InventoryTextType?[]
                {
                    null,
                    InventoryTextType.NonVerseText,
                    InventoryTextType.StudyBibleContent,
                }.Select(textType => new TestCaseData(inventoryId, textType))
            );

    [Test]
    public async Task SettingsSetInventoryItemStatusWrites_Characters_AreTheCharacterLists()
    {
        // The positive control: watching the settings file finds the lists a status change writes
        using var sample = SampleProjectInTempDir.Install();

        var written = await SettingsSetInventoryItemStatusWritesAsync(
            sample,
            CheckType.Character.InternalValue,
            null
        );

        Assert.That(written, Is.SupersetOf(new[] { "ValidCharacters", "InvalidCharacters" }));
    }

    [TestCaseSource(nameof(InventoriesAndTextTypes))]
    public async Task SetProjectSetting_EveryListSetInventoryItemStatusWrites_IsRefusedForAnObserver(
        string inventoryId,
        InventoryTextType? textType
    )
    {
        using var sample = SampleProjectInTempDir.Install();
        var written = await SettingsSetInventoryItemStatusWritesAsync(
            sample,
            inventoryId,
            textType
        );
        // The inventory's options are saved with its statuses, and setInventoryOptionValues gates
        // them too
        written.UnionWith(
            (
                InventoryFactory
                    .CreateInventoryToDescribe(
                        inventoryId,
                        new ChecksDataSource(SampleProjectInTempDir.Project)
                    )
                    .InventoryOptions ?? []
            ).Select(option => option.Name)
        );

        var provider = CreateProjectDataProvider(sample);
        Assert.Multiple(() =>
        {
            foreach (var settingName in written)
            {
                // The role is given in memory only, and a setting write that isn't refused saves
                // the project, which reads its (absent) users list again
                MakeTheUserAnObserver();
                var valueBefore = provider.GetProjectSetting(settingName);
                Assert.That(
                    () => provider.SetProjectSetting(settingName, "§"),
                    Throws
                        .InstanceOf<InvalidOperationException>()
                        .With.Message.Contains("Observers"),
                    settingName
                );
                Assert.That(
                    provider.GetProjectSetting(settingName),
                    Is.EqualTo(valueBefore),
                    settingName
                );
            }
        });
    }

    /// <summary>
    /// The Settings.xml entries that change when the user, with no users list and so the project's
    /// administrator, approves one item and flags another through <c>setInventoryItemStatus</c>
    /// </summary>
    private static async Task<HashSet<string>> SettingsSetInventoryItemStatusWritesAsync(
        SampleProjectInTempDir sample,
        string inventoryId,
        InventoryTextType? textType
    )
    {
        await new InventoryDataProvider(
            sample.Client,
            sample.LocalProjects
        ).RegisterDataProviderAsync();
        var before = ReadSettings(sample);

        foreach (var (key, isValid) in new[] { ("§", true), ("¶", false) })
            await sample.Client.SendRequestAsync<bool>(
                $"{InventoryPrefix}.setInventoryItemStatus",
                [
                    new InventoryItemStatusSelector
                    {
                        ProjectId = sample.ProjectId,
                        InventoryId = inventoryId,
                        Key = key,
                        TextType = textType,
                    },
                    JsonDocument.Parse(isValid ? "true" : "false").RootElement,
                ]
            );

        var after = ReadSettings(sample);
        return after
            .Where(setting => !before.TryGetValue(setting.Key, out var old) || old != setting.Value)
            .Select(setting => setting.Key)
            .Concat(before.Keys.Except(after.Keys))
            .ToHashSet();
    }

    private static Dictionary<string, string> ReadSettings(SampleProjectInTempDir sample) =>
        XElement
            .Load(Path.Join(sample.ProjectFolder, "Settings.xml"))
            .Elements()
            .GroupBy(element => element.Name.LocalName)
            .ToDictionary(group => group.Key, group => group.First().Value);

    private static void MakeTheUserAnObserver()
    {
        var permissions = SampleProjectInTempDir.Project.Permissions;
        if (permissions.GetRole(RegistrationInfo.DefaultUser.Name) == UserRoles.Observer)
            return;
        permissions.CreateFirstAdminUser();
        permissions.ChangeUserRole(RegistrationInfo.DefaultUser.Name, UserRoles.Observer);
        Assert.That(
            permissions.GetRole(RegistrationInfo.DefaultUser.Name),
            Is.EqualTo(UserRoles.Observer)
        );
    }

    private static ParatextProjectDataProvider CreateProjectDataProvider(
        SampleProjectInTempDir sample
    )
    {
        sample
            .Client.RegisterRequestHandlerAsync(
                "object:ProjectSettingsService.isValid",
                new Func<string, object?, object?, object?, bool>((_, _, _, _) => true),
                null
            )
            .Wait();
        sample
            .Client.RegisterRequestHandlerAsync(
                "object:ProjectSettingsService.getDefault",
                new Func<string, object?>(_ => "")
            )
            .Wait();
        return new ParatextProjectDataProvider(
            "inventoryStatusListsGated",
            sample.Client,
            LocalParatextProjects.GetProjectDetails(sample.ProjectId),
            sample.LocalProjects
        );
    }
}
