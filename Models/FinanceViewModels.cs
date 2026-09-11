using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace VivuqeQRSystem.Models
{
    public class FinanceTransactionFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "اختر نوع الحركة.")]
        [Display(Name = "نوع الحركة")]
        public string Type { get; set; } = FinanceTransactionTypes.Expense;

        [Required(ErrorMessage = "اكتب المبلغ.")]
        [Range(typeof(decimal), "0.01", "999999999.99", ErrorMessage = "المبلغ يجب أن يكون أكبر من صفر.")]
        [Display(Name = "المبلغ")]
        public decimal Amount { get; set; }

        [Required(ErrorMessage = "اختر تاريخ الحركة.")]
        [DataType(DataType.Date)]
        [Display(Name = "التاريخ")]
        public DateTime TransactionDate { get; set; }

        [Required(ErrorMessage = "اكتب التصنيف."), StringLength(100)]
        [Display(Name = "التصنيف")]
        public string Category { get; set; } = string.Empty;

        [Required(ErrorMessage = "اكتب اسم الشخص أو الجهة."), StringLength(150)]
        [Display(Name = "استلمنا من / دفعنا إلى")]
        public string PartyName { get; set; } = string.Empty;

        [Required(ErrorMessage = "اكتب اسم الخزنة أو الحساب."), StringLength(100)]
        [Display(Name = "الخزنة أو الحساب")]
        public string AccountName { get; set; } = "كاش";

        [Required(ErrorMessage = "اختر طريقة الدفع."), StringLength(50)]
        [Display(Name = "طريقة الدفع")]
        public string PaymentMethod { get; set; } = "Cash";

        [StringLength(100)]
        [Display(Name = "رقم التحويل أو الفاتورة")]
        public string? ReferenceNumber { get; set; }

        [StringLength(1000)]
        [Display(Name = "ملاحظات")]
        public string? Notes { get; set; }

        [Display(Name = "الحفلة")]
        public int? EventId { get; set; }

        [Display(Name = "الشخص أو الجهة المرتبطة")]
        public int? RelatedContactId { get; set; }

        [Display(Name = "الإيصال")]
        public IFormFile? ReceiptFile { get; set; }

        public string? ExistingReceiptName { get; set; }
        public bool RemoveReceipt { get; set; }

        public List<SelectListItem> Events { get; set; } = [];
        public List<SelectListItem> Contacts { get; set; } = [];
    }

    public class FinanceDashboardViewModel
    {
        public decimal TotalIncome { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal NetBalance => TotalIncome - TotalExpenses;
        public decimal CashIn { get; set; }
        public decimal CashOut { get; set; }
        public decimal CashMovement => CashIn - CashOut;
        public decimal OutstandingAdvances { get; set; }
        public int TransactionCount { get; set; }
        public int CurrentPage { get; set; }
        public int TotalPages { get; set; }

        public int? EventId { get; set; }
        public string? Type { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string? Search { get; set; }

        public List<SelectListItem> Events { get; set; } = [];
        public List<FinanceTransaction> Transactions { get; set; } = [];
        public List<FinanceEventSummaryViewModel> EventSummaries { get; set; } = [];
    }

    public class FinanceEventSummaryViewModel
    {
        public int? EventId { get; set; }
        public string EventName { get; set; } = string.Empty;
        public decimal Income { get; set; }
        public decimal Expenses { get; set; }
        public decimal Net => Income - Expenses;
    }

    public class FinanceContactFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "اكتب اسم الشخص."), StringLength(150)]
        [Display(Name = "الاسم")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "اكتب وظيفة الشخص أو صفته."), StringLength(100)]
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
    }

    public class FinancePersonSummaryViewModel
    {
        public FinanceContact Contact { get; set; } = null!;
        public decimal AdvanceReceived { get; set; }
        public decimal SpentFromAdvance { get; set; }
        public decimal AdvanceReturned { get; set; }
        public decimal DirectPayments { get; set; }
        public decimal PaidToCompany { get; set; }
        public decimal OutstandingAdvance => AdvanceReceived - SpentFromAdvance - AdvanceReturned;
    }

    public class FinancePersonLedgerViewModel : FinancePersonSummaryViewModel
    {
        public List<FinanceTransaction> Transactions { get; set; } = [];
    }
}
