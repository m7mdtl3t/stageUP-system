using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using VivuqeQRSystem.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Authorization;

namespace VivuqeQRSystem.Controllers
{
    public class TicketsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public TicketsController(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // GET: Ticket/{token}
        [Route("Ticket/{token}")]
        public async Task<IActionResult> Index(string token)
        {
            if (string.IsNullOrEmpty(token)) return NotFound();

            var guest = await _context.Guests
                .Include(g => g.Senior)
                .ThenInclude(s => s!.Event)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.TicketToken == token);

            if (guest == null) return NotFound();

            return View(guest);
        }

        // GET: Ticket/QrImage/{token}
        [Route("Ticket/QrImage/{token}")]
        public async Task<IActionResult> QrImage(string token)
        {
            var guest = await _context.Guests
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.TicketToken == token);

            if (guest == null) return NotFound();

            var publicHost = _configuration["PublicHost"];
            var host = !string.IsNullOrWhiteSpace(publicHost) ? publicHost : $"{Request.Scheme}://{Request.Host}";
            var url = $"{host}/Ticket/Scan/{token}";

            using var generator = new QRCodeGenerator();
            using QRCodeData data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
            var qrPng = new PngByteQRCode(data);
            var pngBytes = qrPng.GetGraphic(20);

            return File(pngBytes, "image/png", $"Ticket_{token}.png");
        }

        [Authorize(Roles = "Admin,User")]
        [HttpGet("Ticket/Scan/{token}")]
        public async Task<IActionResult> Scan(string token)
        {
            var guest = await _context.Guests
                .Include(g => g.Senior)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.TicketToken == token);

            if (guest?.Senior == null) return NotFound();

            if (User.IsInRole("User"))
            {
                var username = User.Identity?.Name;
                var assignedEventId = await _context.Users
                    .Where(u => u.Username == username)
                    .Select(u => u.AssignedEventId)
                    .SingleOrDefaultAsync();
                if (!assignedEventId.HasValue || assignedEventId != guest.Senior.EventId)
                    return Forbid();
            }

            return RedirectToAction("Details", "Seniors", new
            {
                id = guest.SeniorId,
                highlightGuest = guest.GuestId
            });
        }
    }
}
