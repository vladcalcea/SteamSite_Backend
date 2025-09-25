using API.Features.Users.Models;

namespace API.Features.Friends.Models
{
    public class Friendship
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        public UserModel User { get; set; }

        public int FriendId { get; set; }
        public UserModel Friend { get; set; }

        public string Status { get; set; } = "Pending"; // "Pending", "Accepted"
        public DateTime CreatedAt { get; set; }
    }
}
