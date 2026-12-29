using System;
using System.Collections.Generic;
using System.Linq;
using Api.Network;
using Domain.Network;
using LightBilling.Mapping.Base;

namespace LightBilling.Mapping;

public sealed class GreyAddressMapper(WhiteAddressMapper white) : AbstractBaseMapper<GreyAddress, GreyAddressDto>
{
    public override GreyAddressDto ToDto(GreyAddress x) => x == null ? null : new()
    {
        Id = x.Id,
        Address = x.Address,
        White = white.ToDto(x.White)
    };

    public override GreyAddress ToEntity(GreyAddressDto x) => x == null ? null : new()
    {
        Id = x.Id ?? 0,
        Address = x.Address,
        White = white.ToEntity(x.White)
    };
}
