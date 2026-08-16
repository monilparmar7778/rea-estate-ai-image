using FluentValidation;

namespace RealEstateAI.Application.Features.Properties.Validators;

public class UpsertPropertyRequestValidator : AbstractValidator<UpsertPropertyRequest>
{
    public UpsertPropertyRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.City).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Locality).NotEmpty().MaximumLength(150);
        RuleFor(x => x.PropertyType).IsInEnum();
        RuleFor(x => x.TransactionType).IsInEnum();
        RuleFor(x => x.AreaUnit).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Price).GreaterThan(0);
        RuleFor(x => x.Area).GreaterThan(0);
        RuleFor(x => x.Bhk).GreaterThan(0).When(x => x.Bhk.HasValue);
        RuleFor(x => x.Floor).GreaterThanOrEqualTo(0).When(x => x.Floor.HasValue);
        RuleFor(x => x.TotalFloors).GreaterThan(0).When(x => x.TotalFloors.HasValue);
        RuleFor(x => x.Bedrooms).GreaterThanOrEqualTo(0).When(x => x.Bedrooms.HasValue);
        RuleFor(x => x.Bathrooms).GreaterThanOrEqualTo(0).When(x => x.Bathrooms.HasValue);
        RuleFor(x => x.Parking).GreaterThanOrEqualTo(0).When(x => x.Parking.HasValue);
        RuleFor(x => x.ReraNumber).MaximumLength(50);
        RuleFor(x => x.BuilderName).MaximumLength(200);
        RuleFor(x => x.Address).MaximumLength(500);
    }
}
