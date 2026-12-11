using System.Collections;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Rpms.Wpf.Common;

/// <summary>
/// ViewModel base with <see cref="INotifyDataErrorInfo"/> (AGENTS.md section 11). The same error store holds
/// client-side checks and the per-field errors returned by the API, so both show next to the field.
/// </summary>
public abstract class ValidatableViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly Dictionary<string, string[]> _errors = [];

    public bool HasErrors => _errors.Count > 0;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName) =>
        propertyName is not null && _errors.TryGetValue(propertyName, out var messages) ? messages : [];

    /// <summary>Replaces the errors of one property; no messages clears them.</summary>
    protected void SetErrors(string propertyName, params string[] messages)
    {
        if (messages.Length > 0)
        {
            _errors[propertyName] = messages;
        }
        else if (!_errors.Remove(propertyName))
        {
            return;
        }

        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
        OnPropertyChanged(nameof(HasErrors));
    }
}
