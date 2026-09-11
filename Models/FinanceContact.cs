using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models
{
    public class FinanceContact
    {
        public int Id { get; set; }

        [Required, StringLength(150)]
        [Display(Name = "الاسم")]
        public string Name { get; set; } = string.Empty;

        [Required, StringLength(100)]
        [Display(Name = "الوظيفة أو الصفة")]
        public string JobTitle { get; set; } = string.Empty;

        [StringLength(150)]
        [Display(Name = "الفريق أو النشاط")]
        public string? GroupName { get; set; }

        [StringLength(50)]
        [Display(Name = "رقم الهاتف")]
        public string? Phone { get; set; }

        [StringLength(500)]
        [Display(Name = "ملاحظات")]
        public string? Notes { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAtUtc { get; set; }

        public ICollection<FinanceTransaction> Transactions { get; set; } = new List<FinanceTransaction>();
    }
}
