using System.Diagnostics.CodeAnalysis;
using Paranext.DataProvider.Projects;
using Paratext.Data.Users;

namespace TestParanextDataProvider.Projects;

/// <summary>
/// A write of an inventory's valid or invalid item setting through <c>setSetting</c> is refused for
/// an Observer or a user with no role, the same rule as <c>setInventoryItemStatus</c>, so no caller
/// gets round a window that shows the inventory read-only. Every other role saves, a Consultant
/// included. Runs against an on-disk copy of the bundled sample project.
/// </summary>
[ExcludeFromCodeCoverage]
[TestFixture]
internal class InventoryStatusSettingsByRoleTests
{
    /// <summary>
    /// The names core's inventory windows write, and the Paratext names the project data provider
    /// maps some of them to, which <c>setSetting</c> also takes
    /// </summary>
    private static readonly string[] s_inventoryStatusSettings =
    [
        "platformScripture.validCharacters",
        "platformScripture.invalidCharacters",
        "platformScripture.repeatableWords",
        "platformScripture.nonRepeatableWords",
        "platformScripture.validMarkers",
        "platformScripture.invalidMarkers",
        "platformScripture.validPunctuation",
        "platformScripture.invalidPunctuation",
        "ValidCharacters",
        "InvalidCharacters",
        "RepeatableWords",
        "NonRepeatableWords",
    ];

    [Test]
    public void SetProjectSetting_InventoryStatusSetting_ObserverOrNoRole_IsRefusedAndWritesNothing(
        [ValueSource(nameof(s_inventoryStatusSettings))] string settingName,
        [Values(UserRoles.Observer, UserRoles.None)] UserRoles role
    )
    {
        using var sample = SampleProjectInTempDir.Install();
        var provider = SetUp(sample, role);
        var valueBefore = provider.GetProjectSetting(settingName);
        var before = sample.SnapshotProjectFolder();

        var refusal = Assert.Throws<InvalidOperationException>(
            () => provider.SetProjectSetting(settingName, "§")
        );

        Assert.That(refusal!.Message, Does.Contain("Observers"));
        Assert.That(sample.SnapshotProjectFolder(), Is.EqualTo(before));
        Assert.That(provider.GetProjectSetting(settingName), Is.EqualTo(valueBefore));
    }

    [Test]
    public void SetProjectSetting_InventoryStatusSetting_RoleNotObserver_SavesTheChange(
        [ValueSource(nameof(s_inventoryStatusSettings))] string settingName,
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
