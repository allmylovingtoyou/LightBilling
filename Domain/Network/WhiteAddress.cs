using Domain.Base;

namespace Domain.Network
{
    public class WhiteAddress : IBaseEntity
    {
        public int Id { get; set; }
        public int? GrayAddressId { get; set; }
        public string Address { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(200)]
        public string Reservation { get; set; }

        public virtual GreyAddress GrayAddress { get; set; }
    }
}
