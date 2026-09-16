using System;
using System.ComponentModel.DataAnnotations;

namespace VivuqeQRSystem.Models
{
    public class AuditLog
    {
        public int Id { get; set; }

        public string Action { get; set; } = string.Empty; // Create, Update, Delete, Login
        public string EntityName { get; set; } = string.Empty; // Senior, Guest, Event, User
        public string EntityId { get; set; } = string.Empty;   // ID of the entity
        
        public string Username { get; set; } = string.Empty;   // Who performed the action
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        
        public string Details { get; set; } = string.Empty;    // JSON or description of changes
    }
}
