using System;
using System.Collections.Generic;
using System.Linq;
using Api.Network;
using Domain.Network;
using LightBilling.Mapping.Base;

namespace LightBilling.Mapping;

public sealed class WhiteAddressMapper : AbstractBaseMapper<WhiteAddress, WhiteAddressDto>
{
    public override WhiteAddressDto ToDto(WhiteAddress x) => x == null ? null : new()
    {
        Id = x.Id,
        GrayAddressId = x.GrayAddressId,
        Address = x.Address
    };

    public override WhiteAddress ToEntity(WhiteAddressDto x) => x == null ? null : new()
    {
        Id = x.Id ?? 0,
        GrayAddressId = x.GrayAddressId,
        Address = x.Address
    };
}
