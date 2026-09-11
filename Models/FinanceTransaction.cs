using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models
{
    public class FinanceTransaction
    {
        public int Id { get; set; }

        [Required, StringLength(20)]
        public string Type { get; set; } = FinanceTransactionTypes.Expense;

        [Range(typeof(decimal), "0.01", "999999999.99")]
        public decimal Amount { get; set; }

        [DataType(DataType.Date)]
        public DateTime TransactionDate { get; set; }

        [Required, StringLength(100)]
        public string Category { get; set; } = string.Empty;

        [Required, StringLength(150)]
        public string PartyName { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string AccountName { get; set; } = "كاش";

        [Required, StringLength(50)]
        public string PaymentMethod { get; set; } = "Cash";

        [StringLength(100)]
        public string? ReferenceNumber { get; set; }

        [StringLength(1000)]
        public string? Notes { get; set; }

        public int? EventId { get; set; }
        public Event? Event { get; set; }

        public int? RelatedUserId { get; set; }
        public User? RelatedUser { get; set; }

        public int? RelatedContactId { get; set; }
        public FinanceContact? RelatedContact { get; set; }

        [StringLength(255)]
        public string? ReceiptOriginalName { get; set; }

        [StringLength(100)]
        public string? ReceiptStoredName { get; set; }

        [StringLength(100)]
        public string? ReceiptContentType { get; set; }

        [Required, StringLength(100)]
        public string CreatedByUsername { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }

        [StringLength(100)]
        public string? UpdatedByUsername { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        public bool IsCancelled { get; set; }

        [StringLength(100)]
        public string? CancelledByUsername { get; set; }

        public DateTime? CancelledAtUtc { get; set; }

        [StringLength(300)]
        public string? CancellationReason { get; set; }
    }

    public static class FinanceTransactionTypes
    {
        public const string Income = "Income";
        public const string Expense = "Expense";
        public const string AdvanceGiven = "AdvanceGiven";
        public const string AdvanceSpent = "AdvanceSpent";
        public const string AdvanceReturned = "AdvanceReturned";

        public static readonly string[] All = [Income, Expense, AdvanceGiven, AdvanceSpent, AdvanceReturned];

        public static bool IsActualIncome(string type) => type == Income;
        public static bool IsActualExpense(string type) => type is Expense or AdvanceSpent;
        public static bool IsCashIn(string type) => type is Income or AdvanceReturned;
        public static bool IsCashOut(string type) => type is Expense or AdvanceGiven;

        public static string DisplayName(string type) => type switch
        {
            Income => "إيراد",
            Expense => "مصروف مباشر",
            AdvanceGiven => "تسليم عهدة",
            AdvanceSpent => "صرف من العهدة",
            AdvanceReturned => "رد العهدة",
            _ => type
        };

        public static string DisplayPaymentMethod(string value) => value switch
        {
            "Cash" => "كاش",
            "Bank Transfer" => "تحويل بنكي",
            "InstaPay" => "إنستاباي",
            "Mobile Wallet" => "محفظة إلكترونية",
            "Card" => "بطاقة",
            "Other" => "أخرى",
            _ => value
        };

        public static string DisplayAccountName(string value) => value switch
        {
            "Cash" => "كاش",
            "Bank Account" => "حساب بنكي",
            "InstaPay" => "إنستاباي",
            "Mobile Wallet" => "محفظة إلكترونية",
            _ => value
        };
    }
}
