using System;
using System.Collections.Generic;
using System.Linq;
using Api.Tariff;
using Domain.Tariff;
using LightBilling.Mapping.Base;

namespace LightBilling.Mapping;

public sealed class TariffMapper : AbstractBaseMapper<Tariff, TariffDto>
{
    public override TariffDto ToDto(Tariff x) => x == null ? null : new()
    {
        Id = x.Id,
        Name = x.Name,
        Comment = x.Comment,
        IsPeriodic = x.IsPeriodic,
        InputRate = x.InputRate,
        OutputRate = x.OutputRate,
        Cost = x.Cost,
        Type = (TariffTypeDto)x.Type
    };

    public override Tariff ToEntity(TariffDto x) => x == null ? null : new()
    {
        Id = x.Id,
        Name = x.Name,
        Comment = x.Comment,
        IsPeriodic = x.IsPeriodic,
        InputRate = x.InputRate,
        OutputRate = x.OutputRate,
        Cost = x.Cost,
        Type = (TariffType)x.Type
    };
}
