using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models
{
    public class User
    {
        public int Id { get; set; }

        [Required]
        [StringLength(150)]
        [Display(Name = "Employee Name")]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string Username { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;

        [Required]
        [StringLength(20)]
        public string Role { get; set; } = "User"; // Default to User

        [Display(Name = "Active Account")]
        public bool IsActive { get; set; } = true;

        [Display(Name = "Record Financial Transactions")]
        public bool CanAddFinance { get; set; }

        [Display(Name = "View Finance and Reports")]
        public bool CanViewFinance { get; set; }

        [Display(Name = "Manage and Approve Finance")]
        public bool CanManageFinance { get; set; }

        public int? AssignedEventId { get; set; }
        public Event? AssignedEvent { get; set; }
    }
}
