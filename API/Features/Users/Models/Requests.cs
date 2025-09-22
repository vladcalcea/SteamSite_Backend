namespace API.Features.Users.Models
{
    public record LoginRequest(string Username, string Password);
    public record AddGameRequest(int GameId);
    public record RegisterRequest(string Username, string Email, string Password, string ConfirmPassword); // 🔑 new
}