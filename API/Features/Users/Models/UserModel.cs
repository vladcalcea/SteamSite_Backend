namespace API.Features.Users.Models
{
    public class UserModel
    {
        public int Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string? Bio { get; set; }

        // New fields for authentication
        public string PasswordHash { get; set; } = string.Empty;

        public string Role { get; set; } = "User"; // default role

        // Navigation property for user's games
        public ICollection<UserGame> UserGames { get; set; } = new List<UserGame>();
    }

    public class UserGame
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public UserModel? User { get; set; }

        public int GameId { get; set; }

        public API.Features.Games.Models.Game? Game { get; set; }

        public int PlaytimeMinutes { get; set; }
    }
}