using System;
using System.Collections.Generic;
using System.Linq;
using Api.User;
using Domain.User;
using LightBilling.Mapping.Base;

namespace LightBilling.Mapping;

public sealed class SystemUserMapper : AbstractBaseMapper<SystemUser, SystemUserDto>
{
    public override SystemUserDto ToDto(SystemUser x) => x == null ? null : new()
    {
        Id = x.Id,
        Login = x.Login,
        Password = x.Password,
        Role = x.Role,
        IsActive = x.isActive
    };

    public override SystemUser ToEntity(SystemUserDto x) => x == null ? null : new()
    {
        Id = x.Id ?? 0,
        Login = x.Login,
        Password = x.Password,
        Role = x.Role,
        isActive = x.IsActive
    };
}
