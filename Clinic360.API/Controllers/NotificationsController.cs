using Clinic360.API.DTOs;
using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Patient")]
    public class NotificationsController : ControllerBase
    {
        private readonly DatabaseService _db;

        public NotificationsController(DatabaseService db)
        {
            _db = db;
        }

        private string Email =>
            User.FindFirstValue(ClaimTypes.Email) ?? "";

        [HttpGet]
        public IActionResult GetMyNotifications()
        {
            var notifications = _db.GetNotificationsByEmail(Email);

            var result = notifications.Select(n => new NotificationDto
            {
                NotificationId = n.NotificationId,
                Title = n.Title,
                Message = n.Message,
                Type = n.Type,
                CreatedAt = n.CreatedAt,
                IsRead = n.IsRead,
                SenderName = n.SenderName
            }).ToList();

            return Ok(result);
        }

        [HttpPut("{id:int}/read")]
        public IActionResult MarkAsRead(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "Invalid notification ID." });

            bool updated = _db.MarkNotificationAsRead(id, Email);

            if (!updated)
                return NotFound(new
                {
                    message = "Notification not found or already read."
                });

            return Ok(new { message = "Notification marked as read." });
        }

        [HttpPut("read-all")]
        public IActionResult MarkAllAsRead()
        {
            _db.MarkAllNotificationsAsReadByEmail(Email);

            return Ok(new
            {
                message = "All notifications marked as read."
            });
        }
    }
}