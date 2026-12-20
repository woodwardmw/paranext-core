using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using Paranext.DataProvider.Checks;
using Paratext.Data.Users;
using TestParanextDataProvider.Projects;

namespace TestParanextDataProvider.Checks;

/// <summary>
/// <c>setInventoryOptionValues</c> refuses a change from an Observer or a user with no role, and
/// saves one from an Administrator, a Translator or a Consultant. Options change what every
/// member's checks find, so core refuses the roles that may not change the project. Runs against an
/// on-disk copy of the bundled sample project.
/// </summary>
[ExcludeFromCodeCoverage]
[TestFixture]
internal class SetInventoryOptionValuesByRoleTests
{
    private const string InventoryPrefix = "object:platformScripture.inventoryDataProvider-data";

    [TestCase(UserRoles.Administrator)]
    [TestCase(UserRoles.TeamMember)]
    [TestCase(UserRoles.Consultant)]
    public async Task SetInventoryOptionValues_RoleThatMayChangeTheProject_SavesTheChange(
        UserRoles role
    )
    {
        using var sample = SampleProjectInTempDir.Install();
        var (selector, newValue) = await SetUpAsync(sample, role);
        var before = sample.SnapshotProjectFolder();

        bool? saved = await SetOptionAsync(sample, selector, newValue);

        Assert.That(saved, Is.True);
        Assert.That(
            sample.SnapshotProjectFolder()["Settings.xml"],
            Is.Not.EqualTo(before["Settings.xml"]),
            "The change must reach the project's settings file"
        );
        Assert.That(await GetOptionAsync(sample, selector), Is.EqualTo(newValue));
    }

    [TestCase(UserRoles.Observer)]
    [TestCase(UserRoles.None)]
    public async Task SetInventoryOptionValues_ObserverOrNoRole_IsRefusedAndWritesNothing(
        UserRoles role
    )
    {
        using var sample = SampleProjectInTempDir.Install();
        var (selector, newValue) = await SetUpAsync(sample, role);
        var valueBefore = await GetOptionAsync(sample, selector);
        var before = sample.SnapshotProjectFolder();

        // Handlers invoked through DummyPapiClient run by reflection, which wraps what they throw
        var wrapper = Assert.ThrowsAsync<TargetInvocationException>(
            () => SetOptionAsync(sample, selector, newValue)
        );

        Assert.That(wrapper!.InnerException, Is.TypeOf<InvalidOperationException>());
        Assert.That(wrapper.InnerException!.Message, Does.Contain("Observers"));
        Assert.That(sample.SnapshotProjectFolder(), Is.EqualTo(before));
        Assert.That(await GetOptionAsync(sample, selector), Is.EqualTo(valueBefore));
    }

    /// <summary>
    /// Gives the user the role, and finds an inventory option that takes yes or no, with the
    /// opposite of its current value to set it to.
    /// </summary>
    private static async Task<(InventoryOptionsSelector selector, bool newValue)> SetUpAsync(
        SampleProjectInTempDir sample,
        UserRoles role
    )
    {
        await new InventoryDataProvider(
            sample.Client,
            sample.LocalProjects
        ).RegisterDataProviderAsync();
        var permissions = SampleProjectInTempDir.Project.Permissions;
        permissions.CreateFirstAdminUser();
        permissions.ChangeUserRole(RegistrationInfo.DefaultUser.Name, role);
        Assert.That(permissions.GetRole(RegistrationInfo.DefaultUser.Name), Is.EqualTo(role));

        foreach (var inventoryId in InventoryFactory.GetAvailableInventoryIds())
        {
            var values = await sample.Client.SendRequestAsync<List<InventoryOptionValue>>(
                $"{InventoryPrefix}.getInventoryOptionValues",
                [
                    new InventoryOptionsSelector
                    {
                        ProjectId = sample.ProjectId,
                        InventoryId = inventoryId,
                    },
                ]
            );
            var yesNo = values!.FirstOrDefault(value => value.OptionValue is bool);
            if (yesNo != null)
                return (
                    new InventoryOptionsSelector
                    {
                        ProjectId = sample.ProjectId,
                        InventoryId = inventoryId,
                        OptionName = yesNo.OptionName,
                    },
                    !(bool)yesNo.OptionValue!
                );
        }

        Assert.Fail("No inventory has an option that takes yes or no");
        throw new UnreachableException();
    }

    private static async Task<object?> GetOptionAsync(
        SampleProjectInTempDir sample,
        InventoryOptionsSelector selector
    ) =>
        (
            await sample.Client.SendRequestAsync<List<InventoryOptionValue>>(
                $"{InventoryPrefix}.getInventoryOptionValues",
                [selector]
            )
        )!
            .Single()
            .OptionValue;

    private static Task<bool> SetOptionAsync(
        SampleProjectInTempDir sample,
        InventoryOptionsSelector selector,
        bool value
    ) =>
        sample.Client.SendRequestAsync<bool>(
            $"{InventoryPrefix}.setInventoryOptionValues",
            [selector, JsonDocument.Parse(value ? "true" : "false").RootElement]
        );
}
