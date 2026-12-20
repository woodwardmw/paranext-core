using System.Diagnostics.CodeAnalysis;
using Paranext.DataProvider.Projects;
using Paratext.Data.Users;

namespace TestParanextDataProvider.Projects;

/// <summary>
/// A write of an inventory's setting (an item status list or an option) through <c>setSetting</c>
/// is refused for an Observer or a user with no role, the same rule as <c>setInventoryItemStatus</c>
/// and <c>setInventoryOptionValues</c>, so no caller gets round a window that shows the inventory
/// read-only. Every other role saves, a Consultant
/// included. Runs against an on-disk copy of the bundled sample project.
/// </summary>
[ExcludeFromCodeCoverage]
[TestFixture]
internal class InventoryStatusSettingsByRoleTests
{
    /// <summary>
    /// The names core's inventory windows write, and Paratext's own names for the same lists, which
    /// <c>setSetting</c> also takes
    /// </summary>
    private static readonly string[] s_inventorySettings =
    [
        "platformScripture.validCharacters",
        "platformScripture.invalidCharacters",
        "platformScripture.repeatableWords",
        "platformScripture.nonRepeatableWords",
        "platformScripture.validPunctuation",
        "platformScripture.invalidPunctuation",
        "ValidCharacters",
        "InvalidCharacters",
        "RepeatableWords",
        "NonRepeatableWords",
        "ValidPunctuation",
        "InvalidPunctuation",
        // A non-verse list, and one list or option of each other inventory; every name is pinned
        // by InventoryStatusListsGatedTests
        "ValidCharacters_NonText",
        "MatchedPairingCharacters",
        "Pairs",
        "ValidQuotationMarks",
        "InvalidQuotationTypes",
        "ValidMixedCapitalization",
        "ValidSentenceFinalPunctCapitalization",
        "ValidUncapitalizedStyles",
        "ValidParagraphFinalPunctuationItems",
    ];

    [Test]
    public void SetProjectSetting_InventoryStatusSetting_ObserverOrNoRole_IsRefusedAndWritesNothing(
        [ValueSource(nameof(s_inventorySettings))] string settingName,
        [Values(UserRoles.Observer, UserRoles.None)] UserRoles role
    )
    {
        using var sample = SampleProjectInTempDir.Install();
        var provider = SetUp(sample, role);
        var valueBefore = provider.GetProjectSetting(settingName);

        var refusal = Assert.Throws<InvalidOperationException>(
            () => provider.SetProjectSetting(settingName, "§")
        );

        Assert.That(refusal!.Message, Does.Contain("Observers"));
        // The setting in memory is what the next save writes, so reading it back shows nothing was
        // written
        Assert.That(provider.GetProjectSetting(settingName), Is.EqualTo(valueBefore));
    }

    [Test]
    public void SetProjectSetting_InventoryStatusSetting_RoleNotObserver_SavesTheChange(
        [ValueSource(nameof(s_inventorySettings))] string settingName,
        [Values(UserRoles.Administrator, UserRoles.TeamMember, UserRoles.Consultant)] UserRoles role
    )
    {
        using var sample = SampleProjectInTempDir.Install();
        var provider = SetUp(sample, role);

        bool saved = provider.SetProjectSetting(settingName, "§");

        Assert.That(saved, Is.True);
        Assert.That(provider.GetProjectSetting(settingName), Is.EqualTo("§"));
    }

    private static ParatextProjectDataProvider SetUp(SampleProjectInTempDir sample, UserRoles role)
    {
        sample
            .Client.RegisterRequestHandlerAsync(
                "object:ProjectSettingsService.isValid",
                new Func<string, object?, object?, object?, bool>((_, _, _, _) => true),
                null
            )
            .Wait();
        // A setting the project does not hold reads the platform's default for it
        sample
            .Client.RegisterRequestHandlerAsync(
                "object:ProjectSettingsService.getDefault",
                new Func<string, object?>(_ => "")
            )
            .Wait();
        var permissions = SampleProjectInTempDir.Project.Permissions;
        permissions.CreateFirstAdminUser();
        permissions.ChangeUserRole(RegistrationInfo.DefaultUser.Name, role);
        Assert.That(permissions.GetRole(RegistrationInfo.DefaultUser.Name), Is.EqualTo(role));

        return new ParatextProjectDataProvider(
            "inventoryStatusSettingsByRole",
            sample.Client,
            LocalParatextProjects.GetProjectDetails(sample.ProjectId),
            sample.LocalProjects
        );
    }
}
