using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;
using Rpms.Wpf.Auth;
using Rpms.Wpf.Common;

namespace Rpms.Wpf.Execution;

/// <summary>What the signed-in user may do on SCR-06 and SCR-07; the API still enforces every permission.</summary>
public sealed record ExecutionRoles(bool IsPi, bool IsResearcher, bool IsResearchOffice)
{
    /// <summary>A Researcher or the PI: uploads files, updates progress, claims expenses (SRS 4.4).</summary>
    public bool IsMember => IsPi || IsResearcher;

    public static ExecutionRoles From(CurrentUserResponse user) => new(
        user.Roles.Contains(RoleNames.PrincipalInvestigator),
        user.Roles.Contains(RoleNames.Researcher),
        user.Roles.Contains(RoleNames.ResearchOffice));
}

/// <summary>A panel of SCR-06 or SCR-07: a status line, and API field errors shown next to the fields.</summary>
public abstract partial class PanelViewModel : ValidatableViewModel
{
    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    /// <summary>The camelCase request field names of the API and the properties that show their errors.</summary>
    protected virtual IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>();

    /// <summary>Runs one API action; an <see cref="ApiException"/> becomes field errors and a red message.</summary>
    protected async Task<bool> RunAsync(Func<Task> work)
    {
        Message = null;
        foreach (var property in ApiFields.Values)
        {
            SetErrors(property);
        }

        try
        {
            await work();
            return true;
        }
        catch (ApiException ex)
        {
            foreach (var (field, property) in ApiFields)
            {
                if (ex.FieldErrors.TryGetValue(field, out var messages))
                {
                    SetErrors(property, messages);
                }
            }

            Show(ex.Message, isError: true);
            return false;
        }
    }

    protected void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);

    /// <summary>Sets or clears the error of one property; returns true when it is valid.</summary>
    protected bool Check(string property, string? error)
    {
        SetErrors(property, error is null ? [] : [error]);
        return error is null;
    }
}
