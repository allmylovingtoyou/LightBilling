using System.Collections.Generic;
using System.Linq;

namespace LightBilling.Mapping.Base;

public abstract class AbstractBaseMapper<TEntity, TDto>
{
    public abstract TDto ToDto(TEntity entity);
    public abstract TEntity ToEntity(TDto dto);
    public List<TDto> ToDto(IEnumerable<TEntity> entities) => entities.Select(ToDto).ToList();
    public List<TEntity> ToEntity(IEnumerable<TDto> dtos) => dtos.Select(ToEntity).ToList();
}
