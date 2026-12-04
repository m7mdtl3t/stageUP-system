using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace VivuqeQRSystem.Models;

public class FoodTruckMenuItem
{
    public static IReadOnlyList<string> StandardNames { get; } =
        Array.AsReadOnly(new[] { "Hot Dog", "Burger (Beef)", "Burger (Fried Chicken)" });

    public int Id { get; set; }
    public int EventId { get; set; }
    public Event Event { get; set; } = null!;
    [MaxLength(100)]
    public string Name { get; set; } = "";
    public int PricePiasters { get; set; }
    [MaxLength(100)]
    public string? StandardName { get; set; }
    public bool IsDeleted { get; set; }
    public bool HasImage { get; set; }
    public bool IsActive { get; set; } = true;
}

public class FoodTruckMenuImage
{
    [Key]
    public int FoodTruckMenuItemId { get; set; }
    public FoodTruckMenuItem MenuItem { get; set; } = null!;
    public byte[] Data { get; set; } = [];
    public string ContentType { get; set; } = "";
}

public class FoodTruckDelivery
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event Event { get; set; } = null!;
    public int SeniorId { get; set; }
    [MaxLength(200)]
    public string SeniorName { get; set; } = "";
    [MaxLength(300)]
    public string? RequestedMeal { get; set; }
    [MaxLength(300)]
    public string DeliveredMeal { get; set; } = "";
    public DateTime DeliveredAtUtc { get; set; }
    [MaxLength(100)]
    public string DeliveredBy { get; set; } = "";
    public DateTime? VoidedAtUtc { get; set; }
    [MaxLength(100)]
    public string? VoidedBy { get; set; }
    [MaxLength(250)]
    public string? VoidReason { get; set; }
}

public class FoodTruckOrder
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event Event { get; set; } = null!;
    public int Number { get; set; }
    public Guid RequestId { get; set; }
    [MaxLength(100)]
    public string? CustomerName { get; set; }
    [MaxLength(20)]
    public string PaymentMethod { get; set; } = "";
    public string ItemsJson { get; set; } = "[]";
    public int TotalPiasters { get; set; }
    public DateTime OrderedAtUtc { get; set; }
    [MaxLength(100)]
    public string OrderedBy { get; set; } = "";
    public DateTime? ReadyAtUtc { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    [MaxLength(100)]
    public string? DeliveredBy { get; set; }

    [NotMapped]
    public FoodTruckOrderLine[] Items => JsonSerializer.Deserialize<FoodTruckOrderLine[]>(ItemsJson) ?? [];
}

public sealed record FoodTruckOrderLine(string Name, int UnitPricePiasters, int Quantity);
public sealed record FoodTruckSenior(int Id, string Name, string? Meal, FoodTruckDelivery? Delivery, bool IsManuallyExcluded);
public sealed record FoodTruckQuestion(int Id, string Label);
public sealed record FoodTruckViewModel(
    Event Event, FoodTruckQuestion[] Questions, PollOption[] MealOptions, FoodTruckSenior[] Seniors,
    FoodTruckMenuItem[] Menu, FoodTruckOrder[] Orders, FoodTruckOrder? SelectedOrder,
    FoodTruckDelivery[] VoidedDeliveries, FoodTruckSenior[] HiddenSeniors);
