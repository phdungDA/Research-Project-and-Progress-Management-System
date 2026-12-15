using Rpms.Wpf.Api;

namespace Rpms.Wpf.Decisions;

/// <summary>SCR-05: the committee decides on proposals and evaluates finished projects.</summary>
public sealed class CommitteeViewModel(ApiClient api)
{
    public DecisionsViewModel Decisions { get; } = new(api);

    public EvaluationsViewModel Evaluations { get; } = new(api);
}
