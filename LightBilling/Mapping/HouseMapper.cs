using System;
using System.Collections.Generic;
using System.Linq;
using Api.House;
using Domain.House;
using LightBilling.Mapping.Base;

namespace LightBilling.Mapping;

public sealed class HouseMapper(SubnetMapper subnet) : AbstractBaseMapper<House, HouseDto>
{
    public override HouseDto ToDto(House x) => x == null ? null : new()
    {
        Id = x.Id,
        Address = x.Address,
        Number = x.Number,
        AdditionalNumber = x.AdditionalNumber,
        Comment = x.Comment,
        Porch = x.Porch,
        SubnetId = x.SubnetId,
        Subnet = subnet.ToInfoDto(x.Subnet)
    };

    public override House ToEntity(HouseDto x) => x == null ? null : new()
    {
        Id = x.Id ?? 0,
        Address = x.Address,
        Number = x.Number,
        AdditionalNumber = x.AdditionalNumber,
        Comment = x.Comment,
        Porch = x.Porch,
        SubnetId = x.SubnetId
    };

    public HouseInfoDto ToInfoDto(House x) => x == null ? null : new()
    {
        Id = x.Id,
        Address = x.Address,
        Number = x.Number,
        AdditionalNumber = x.AdditionalNumber,
        Comment = x.Comment,
        Porch = x.Porch,
        SubnetString = x.Subnet == null ? null : $"{x.Subnet.Net}/{x.Subnet.Mask}"
    };

    public List<HouseInfoDto> ToInfoDto(IEnumerable<House> entities) => entities.Select(ToInfoDto).ToList();
}
