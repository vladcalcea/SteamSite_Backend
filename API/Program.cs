using API.Context;
using API.Features.Games.Models;
using API.Features.Users.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("MainConnectionString");
builder.Services.AddDbContext<MainContext>(options =>
    options.UseSqlServer(connectionString));

// JWT Authentication settings
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"] ?? "YourSuperSecretKeyThatIsAtLeast32CharactersLong!";
var issuer = jwtSettings["Issuer"] ?? "YourApiIssuer";
var audience = jwtSettings["Audience"] ?? "YourApiAudience";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey))
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (string.IsNullOrEmpty(context.Token) &&
                    context.Request.Cookies.ContainsKey("jwt"))
                {
                    context.Token = context.Request.Cookies["jwt"];
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// Enable controllers and Swagger
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Add CORS for React frontend
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        policy.WithOrigins("http://localhost:5174")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Ensure DB is migrated + seed admin account
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<MainContext>();
    context.Database.Migrate();

    if (!context.Users.Any(u => u.Role == "Admin"))
    {
        var hasher = new PasswordHasher<UserModel>();
        var admin = new UserModel
        {
            Username = "admin",
            Email = "admin@example.com",
            Role = "Admin"
        };
        admin.PasswordHash = hasher.HashPassword(admin, "Admin123!");
        context.Users.Add(admin);
        context.SaveChanges();
    }
}

// Middleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.Context.Request.Path.StartsWithSegments("/images"))
        {
            ctx.Context.Response.Headers.Append("Access-Control-Allow-Origin", "http://localhost:5174");
            ctx.Context.Response.Headers.Append("Access-Control-Allow-Credentials", "true");
        }
    }
});
app.UseCors("AllowReactApp");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

//
// 🔑 JWT generator
//
string GenerateJwtToken(string username, string role = "User")
{
    var tokenHandler = new JwtSecurityTokenHandler();
    var key = Encoding.UTF8.GetBytes(secretKey);

    var tokenDescriptor = new SecurityTokenDescriptor
    {
        Subject = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, username),
            new Claim(ClaimTypes.Role, role),
            new Claim("username", username)
        }),
        Expires = DateTime.UtcNow.AddHours(24),
        Issuer = issuer,
        Audience = audience,
        SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256)
    };

    var token = tokenHandler.CreateToken(tokenDescriptor);
    return tokenHandler.WriteToken(token);
}

//
// 🔹 REGISTER
//
app.MapPost("/api/auth/register", async (MainContext context, RegisterRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Username) ||
        string.IsNullOrWhiteSpace(request.Email) ||
        string.IsNullOrWhiteSpace(request.Password) ||
        string.IsNullOrWhiteSpace(request.ConfirmPassword))
    {
        return Results.BadRequest(new { message = "All fields are required" });
    }

    if (!request.Email.Contains("@"))
        return Results.BadRequest(new { message = "Invalid email address" });

    if (request.Password != request.ConfirmPassword)
        return Results.BadRequest(new { message = "Passwords do not match" });

    if (await context.Users.AnyAsync(u => u.Username == request.Username))
        return Results.BadRequest(new { message = "Username already exists" });

    if (await context.Users.AnyAsync(u => u.Email == request.Email))
        return Results.BadRequest(new { message = "Email already exists" });

    var hasher = new PasswordHasher<UserModel>();
    var user = new UserModel
    {
        Username = request.Username,
        Email = request.Email,
        Role = "User"
    };
    user.PasswordHash = hasher.HashPassword(user, request.Password);

    context.Users.Add(user);
    await context.SaveChangesAsync();

    return Results.Created($"/api/auth/users/{user.Id}", new { message = "User created successfully" });
});

//
// 🔹 LOGIN (DB + password hash)
//
app.MapPost("/api/auth/login", async (HttpContext http, MainContext context, LoginRequest request) =>
{
    var user = await context.Users.FirstOrDefaultAsync(u => u.Username == request.Username);
    if (user == null)
        return Results.Unauthorized();

    var hasher = new PasswordHasher<UserModel>();
    var result = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

    if (result == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    var token = GenerateJwtToken(user.Username, user.Role);

    http.Response.Cookies.Append("jwt", token, new CookieOptions
    {
        HttpOnly = true,
        Secure = false,
        SameSite = SameSiteMode.Lax,
        Expires = DateTime.UtcNow.AddHours(24)
    });

    return Results.Ok(new { message = "Login successful" });
});

//
// 🔹 LOGOUT
//
app.MapPost("/api/auth/logout", (HttpContext http) =>
{
    http.Response.Cookies.Delete("jwt");
    return Results.Ok(new { message = "Logged out" });
});

//
// 🔹 ME
//
app.MapGet("/api/auth/me", [Authorize] (ClaimsPrincipal user) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var role = user.FindFirst(ClaimTypes.Role)?.Value;
    return Results.Ok(new { Username = username, Role = role });
});

//
// 🔹 PROFILE (safe fields only)
//
app.MapGet("/api/profile", [Authorize] async (ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    if (string.IsNullOrEmpty(username))
        return Results.Unauthorized();

    var profile = await context.Users
        .Where(u => u.Username == username)
        .Select(u => new
        {
            u.Username,
            u.Email,
            u.Bio,
            u.Role
        })
        .FirstOrDefaultAsync();

    if (profile == null)
        return Results.NotFound(new { error = "Profile not found" });

    return Results.Ok(profile);
});

//
// 🔹 GAMES ENDPOINTS
//

// POST create new game
app.MapPost("/api/games", [Authorize(Roles = "Admin")] async (HttpRequest request, MainContext context) =>
{
    Game? game = null;
    string? headerImageFileName = null;
    string? backgroundImageFileName = null;

    if (request.ContentType != null && request.ContentType.Contains("application/json"))
    {
        game = await request.ReadFromJsonAsync<Game>();
        if (game == null)
            return Results.BadRequest(new { error = "Invalid JSON body" });
        if (string.IsNullOrWhiteSpace(game.Name))
            return Results.BadRequest(new { error = "Game name is required" });
    }
    else
    {
        var form = await request.ReadFormAsync();
        var name = form["name"];
        if (string.IsNullOrWhiteSpace(name))
            return Results.BadRequest(new { error = "Game name is required" });

        decimal.TryParse(form["price"], out var price);
        DateTime? releaseDate = null;
        if (DateTime.TryParse(form["releaseDate"], out var date))
            releaseDate = date;

        bool isFeatured = form["isFeatured"] == "true";
        bool isPublished = form["isPublished"] == "true";

        game = new Game
        {
            Name = name,
            ShortDescription = form["shortDescription"],
            DetailedDescription = form["detailedDescription"],
            Price = price,
            Developer = form["developer"],
            Publisher = form["publisher"],
            Categories = form["categories"],
            Tags = form["tags"],
            ReleaseDate = releaseDate,
            IsFeatured = isFeatured,
            IsPublished = isPublished,
        };

        var headerFile = form.Files["headerImage"];
        if (headerFile != null && headerFile.Length > 0)
        {
            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(headerFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await headerFile.CopyToAsync(stream);
            }

            headerImageFileName = fileName;
        }

        var backgroundFile = form.Files["backgroundImage"];
        if (backgroundFile != null && backgroundFile.Length > 0)
        {
            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(backgroundFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await backgroundFile.CopyToAsync(stream);
            }

            backgroundImageFileName = fileName;
        }

        game.HeaderImageUrl = headerImageFileName != null ? $"/images/{headerImageFileName}" : null;
        game.BackgroundImage = backgroundImageFileName != null ? $"/images/{backgroundImageFileName}" : null;
    }

    context.Games.Add(game);
    await context.SaveChangesAsync();

    return Results.Created($"/api/games/{game.GameId}", game);
});

// PUT update game
app.MapPut("/api/games/{id:int}", [Authorize(Roles = "Admin")] async (int id, HttpRequest request, MainContext context) =>
{
    var game = await context.Games.FindAsync(id);
    if (game is null) return Results.NotFound(new { error = "Game not found" });

    if (request.ContentType != null && request.ContentType.Contains("application/json"))
    {
        var updatedGame = await request.ReadFromJsonAsync<Game>();
        if (updatedGame == null)
            return Results.BadRequest(new { error = "Invalid JSON body" });
        if (string.IsNullOrWhiteSpace(updatedGame.Name))
            return Results.BadRequest(new { error = "Game name is required" });

        game.Name = updatedGame.Name;
        game.ShortDescription = updatedGame.ShortDescription;
        game.DetailedDescription = updatedGame.DetailedDescription;
        game.Price = updatedGame.Price;
        game.Developer = updatedGame.Developer;
        game.Publisher = updatedGame.Publisher;
        game.Categories = updatedGame.Categories;
        game.Tags = updatedGame.Tags;
        game.ReleaseDate = updatedGame.ReleaseDate;
        game.IsFeatured = updatedGame.IsFeatured;
        game.IsPublished = updatedGame.IsPublished;
    }
    else
    {
        var form = await request.ReadFormAsync();
        var name = form["name"];
        if (string.IsNullOrWhiteSpace(name))
            return Results.BadRequest(new { error = "Game name is required" });

        decimal.TryParse(form["price"], out var price);
        DateTime? releaseDate = null;
        if (DateTime.TryParse(form["releaseDate"], out var date))
            releaseDate = date;

        bool isFeatured = form["isFeatured"] == "true";
        bool isPublished = form["isPublished"] == "true";

        game.Name = name;
        game.ShortDescription = form["shortDescription"];
        game.DetailedDescription = form["detailedDescription"];
        game.Price = price;
        game.Developer = form["developer"];
        game.Publisher = form["publisher"];
        game.Categories = form["categories"];
        game.Tags = form["tags"];
        game.ReleaseDate = releaseDate;
        game.IsFeatured = isFeatured;
        game.IsPublished = isPublished;

        var headerFile = form.Files["headerImage"];
        if (headerFile != null && headerFile.Length > 0)
        {
            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(headerFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await headerFile.CopyToAsync(stream);
            }

            game.HeaderImageUrl = $"/images/{fileName}";
        }

        var backgroundFile = form.Files["backgroundImage"];
        if (backgroundFile != null && backgroundFile.Length > 0)
        {
            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(backgroundFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await backgroundFile.CopyToAsync(stream);
            }

            game.BackgroundImage = $"/images/{fileName}";
        }
    }

    await context.SaveChangesAsync();
    return Results.Ok(game);
});

// GET all games
app.MapGet("/api/games", async (MainContext context) =>
{
    var games = await context.Games
        .OrderByDescending(g => g.GameId)
        .ToListAsync();

    return Results.Ok(games);
});

// GET game by ID
app.MapGet("/api/games/{id:int}", async (int id, MainContext context) =>
{
    var game = await context.Games.FirstOrDefaultAsync(g => g.GameId == id && g.IsPublished);
    return game is not null ? Results.Ok(game) : Results.NotFound();
});

// DELETE game
app.MapDelete("/api/games/{id:int}", [Authorize(Roles = "Admin")] async (int id, MainContext context) =>
{
    var game = await context.Games.FindAsync(id);
    if (game is null)
        return Results.NotFound(new { error = "Game not found" });

    context.Games.Remove(game);
    await context.SaveChangesAsync();
    return Results.Ok(new { message = "Game deleted successfully" });
});

//
// 🔹 USER LIBRARY ENDPOINTS
//

// GET current user's games
app.MapGet("/api/users/me/games", [Authorize] async (ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    if (string.IsNullOrEmpty(username))
        return Results.Unauthorized();

    var userEntity = await context.Users.Include(u => u.UserGames)
        .FirstOrDefaultAsync(u => u.Username == username);

    if (userEntity == null)
        return Results.NotFound(new { error = "User not found" });

    var games = await context.UserGames
        .Where(ug => ug.UserId == userEntity.Id)
        .Include(ug => ug.Game)
        .Select(ug => new
        {
            ug.Game.GameId,
            ug.Game.Name,
            ug.Game.HeaderImageUrl,
            ug.PlaytimeMinutes
        })
        .ToListAsync();

    return Results.Ok(games);
});

// POST add game to library
app.MapPost("/api/profile/add", [Authorize] async (HttpRequest request, ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    if (string.IsNullOrEmpty(username))
        return Results.Unauthorized();

    var userEntity = await context.Users.FirstOrDefaultAsync(u => u.Username == username);
    if (userEntity == null)
        return Results.NotFound(new { error = "User not found" });

    int gameId = 0;

    if (request.ContentType != null && request.ContentType.Contains("application/json"))
    {
        var body = await request.ReadFromJsonAsync<AddGameRequest>();
        if (body == null || body.GameId <= 0)
            return Results.BadRequest(new { error = "Invalid or missing gameId" });
        gameId = body.GameId;
    }
    else
    {
        var form = await request.ReadFormAsync();
        if (!int.TryParse(form["gameId"], out gameId) || gameId <= 0)
            return Results.BadRequest(new { error = "Invalid or missing gameId" });
    }

    var game = await context.Games.FindAsync(gameId);
    if (game == null)
        return Results.NotFound(new { error = "Game not found" });

    bool alreadyOwned = await context.UserGames.AnyAsync(ug => ug.UserId == userEntity.Id && ug.GameId == gameId);
    if (alreadyOwned)
        return Results.BadRequest(new { error = "Game already in your library" });

    var userGame = new UserGame
    {
        UserId = userEntity.Id,
        GameId = gameId,
        PlaytimeMinutes = 0
    };

    context.UserGames.Add(userGame);
    await context.SaveChangesAsync();

    return Results.Ok(new { message = "Game added to your library" });
});

app.Run();

//
// 🔹 RECORD TYPES
//
public record RegisterRequest(string Username, string Email, string Password, string ConfirmPassword);
public record LoginRequest(string Username, string Password);
public record AddGameRequest(int GameId);
