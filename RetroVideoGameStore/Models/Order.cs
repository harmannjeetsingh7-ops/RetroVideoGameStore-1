
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace RetroVideoGameStore.Models
{
    [Index(nameof(PaymentAttemptId), IsUnique = true)]
    public class Order
    {
        public int OrderId { get; set; }

        [Display(Name = "Order Date")]
        public DateTime OrderDate { get; set; }

        [Display(Name = "Order Total")]
        public double OrderTotal { get; set; }

        [Required]
        [Display(Name = "First Name")]
        [MaxLength(50)]
        public string FirstName { get; set; } = "";

        [Required]
        [Display(Name = "Last Name")]
        [MaxLength(50)]
        public string LastName { get; set; } = "";

        [Required]
        [MaxLength(255)]
        public string Address { get; set; } = "";

        [Required]
        [MaxLength(50)]
        public string City { get; set; } = "";

        [Required]
        [MaxLength(2)]
        public string Province { get; set; } = "";

        [Required]
        [MaxLength(10)]
        [Display(Name = "Postal Code")]
        public string PostalCode { get; set; } = "";

        [Required]
        [MaxLength(15)]
        public string Phone { get; set; } = "";

        [Required]
        [Display(Name = "Email")]
        [MaxLength(100)]
        public string CustomerId { get; set; } = "";

        public List<OrderDetail>? OrderDetails { get; set; }

        public string? PaymentAttemptId { get; set; }

        public string? StripeSessionId { get; set; }

        [ConcurrencyCheck]
        public bool IsPaid { get; set; } = false;
    }
}
