using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Domain.Enums;

namespace Rpms.Application.Deliverables;

public sealed class DeliverableListQueryValidator : ListQueryRules<DeliverableListQuery>
{
    private static readonly string[] SortFields = ["submittedat", "title", "status", "type"];

    public DeliverableListQueryValidator()
    {
        RuleFor(q => q.Status).Must(s => s is null || EnumText.TryParse<DeliverableStatus>(s, out _))
            .WithMessage("'Status' must be SUBMITTED, VERIFIED or REJECTED.");
        RuleFor(q => q.Type).Must(s => s is null || EnumText.TryParse<DeliverableType>(s, out _))
            .WithMessage("'Type' must be REPORT, PAPER, SOFTWARE or DATASET.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: submittedAt, title, status, type.");
    }
}

/// <summary>Format checks of the text fields. The file itself is checked by the service.</summary>
public abstract class DeliverableFormRules<TForm> : AbstractValidator<TForm>
    where TForm : DeliverableForm
{
    protected DeliverableFormRules()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Type).Must(t => EnumText.TryParse<DeliverableType>(t, out _))
            .WithMessage("'Type' must be REPORT, PAPER, SOFTWARE or DATASET.");
    }
}

public sealed class DeliverableFormValidator : DeliverableFormRules<DeliverableForm>;

public sealed class CreateDeliverableFormValidator : DeliverableFormRules<CreateDeliverableForm>
{
    public CreateDeliverableFormValidator()
    {
        RuleFor(x => x.IsRequired).NotNull();
    }
}

public sealed class VerifyDeliverableRequestValidator : AbstractValidator<VerifyDeliverableRequest>
{
    public VerifyDeliverableRequestValidator()
    {
        RuleFor(x => x.Status).Must(s => IsStatus(s, DeliverableStatus.Verified) || IsStatus(s, DeliverableStatus.Rejected))
            .WithMessage("'Status' must be VERIFIED or REJECTED.");
        RuleFor(x => x.Reason).MaximumLength(1000);
        RuleFor(x => x.Reason).NotEmpty().When(x => IsStatus(x.Status, DeliverableStatus.Rejected));
    }

    private static bool IsStatus(string? text, DeliverableStatus status) =>
        EnumText.TryParse<DeliverableStatus>(text, out var parsed) && parsed == status;
}
