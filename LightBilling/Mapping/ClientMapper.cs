using System;
using System.Collections.Generic;
using System.Linq;
using Api.Client;
using Domain.Client;
using LightBilling.Mapping.Base;
using Api.Client.Status;

namespace LightBilling.Mapping;

public sealed class ClientMapper(HouseMapper house, GreyAddressMapper grey, WhiteAddressMapper white, TariffMapper tariff) : AbstractBaseMapper<Client, ClientDto>
{
    public override ClientDto ToDto(Client x) => x == null ? null : new()
    {
        Id = x.Id,
        FullName = x.FullName,
        Login = x.Login,
        Password = x.Password,
        PassportData = x.PassportData,
        PhoneNumber = x.PhoneNumber,
        HwIpAddress = x.HwIpAddress,
        HwPort = x.HwPort,
        Comment = x.Comment,
        Balance = x.Balance,
        Credit = x.Credit,
        CreditValidFrom = x.CreditValidFrom,
        CreditValidTo = x.CreditValidTo,
        IsActive = x.IsActive,
        IsDeleted = x.IsDeleted,
        HouseId = x.HouseId,
        ApartmentNumber = x.ApartmentNumber,
        MacAddress = x.MacAddress,
        GreyAddressId = x.GreyAddressId,
        House = house.ToInfoDto(x.House),
        GreyAddress = grey.ToDto(x.GreyAddress),
        WhiteAddress = white.ToDto(x.GreyAddress?.White),
        WhiteAddressId = x.GreyAddress?.White?.Id,
        Tariffs = (x.JoinTariffs ?? []).Select(j => tariff.ToDto(j.Tariff)).ToList(),
        TariffIds = (x.JoinTariffs ?? []).Select(j => j.TariffId).ToList(),
        Status = CalculateClientStatus(x)
    };

    public override Client ToEntity(ClientDto x) => x == null ? null : new()
    {
        Id = x.Id ?? 0,
        FullName = x.FullName,
        Login = x.Login,
        Password = x.Password,
        PassportData = x.PassportData,
        PhoneNumber = x.PhoneNumber,
        HwIpAddress = x.HwIpAddress,
        HwPort = x.HwPort,
        Comment = x.Comment,
        Balance = x.Balance,
        Credit = x.Credit,
        CreditValidFrom = x.CreditValidFrom,
        CreditValidTo = x.CreditValidTo,
        IsActive = x.IsActive,
        IsDeleted = x.IsDeleted,
        HouseId = x.HouseId,
        ApartmentNumber = x.ApartmentNumber,
        MacAddress = x.MacAddress,
        GreyAddressId = x.GreyAddressId
    };

    public ClientInfoDto ToInfoDto(Client x) => x == null ? null : new()
    {
        Id = x.Id,
        FullName = x.FullName,
        Login = x.Login,
        Balance = x.Balance,
        IsActive = x.IsActive,
        House = house.ToDto(x.House),
        Status = CalculateClientStatus(x)
    };

    public List<ClientInfoDto> ToInfoDto(IEnumerable<Client> entities) => entities.Select(ToInfoDto).ToList();

    public static ClientStatus CalculateClientStatus(Client client)
    {
        if (!client.IsActive)
        {
            return ClientStatus.NotActive;
        }

        double amount = 0;
        amount = client.CreditValidFrom.HasValue && client.CreditValidTo.HasValue
            ? GetByCredit(client.CreditValidFrom.Value, client.CreditValidTo.Value, client.Balance, client.Credit)
            : client.Balance;

        return amount < 0
            ? ClientStatus.NegativeBalance
            : ClientStatus.Active;
    }

    private static double GetByCredit(DateTime from, DateTime to, double balance, double credit)
    {
        double amount;
        amount = (from <= DateTime.Now && to >= DateTime.Now)
            ? amount = balance + credit
            : balance;
        return amount;
    }
}
