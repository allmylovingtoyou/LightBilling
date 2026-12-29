using System;
using System.Collections.Generic;
using System.Linq;
using Api.Network;
using Domain.Network;
using LightBilling.Mapping.Base;

namespace LightBilling.Mapping;

public sealed class SubnetMapper(GreyAddressMapper grey) : AbstractBaseMapper<Subnet, SubnetDto>
{
    public override SubnetDto ToDto(Subnet x) => x == null ? null : new()
    {
        Id = x.Id,
        Net = x.Net,
        Mask = x.Mask,
        Gateway = x.Gateway,
        Addresses = grey.ToDto(x.Addresses ?? [])
    };

    public override Subnet ToEntity(SubnetDto x) => x == null ? null : new()
    {
        Id = x.Id ?? 0,
        Net = x.Net,
        Mask = x.Mask,
        Gateway = x.Gateway,
        Addresses = grey.ToEntity(x.Addresses ?? [])
    };

    public SubnetInfoDto ToInfoDto(Subnet x) => x == null ? null : new()
    {
        Id = x.Id,
        Net = x.Net,
        Mask = x.Mask,
        Gateway = x.Gateway
    };

    public List<SubnetInfoDto> ToInfoDto(IEnumerable<Subnet> entities) => entities.Select(ToInfoDto).ToList();
}
