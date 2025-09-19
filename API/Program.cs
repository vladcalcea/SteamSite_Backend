using API.Context;
using API.Features.Games.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;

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

var app = builder.Build();

// Middleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles(); // ✅ Serve /wwwroot/images
app.UseCors("AllowReactApp");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Auth + JWT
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

app.MapPost("/api/auth/login", (HttpContext http, LoginRequest request) =>
{
    if ((request.Username == "admin" && request.Password == "password123") ||
        (request.Username == "user" && request.Password == "password123"))
    {
        var role = request.Username == "admin" ? "Admin" : "User";
        var token = GenerateJwtToken(request.Username, role);

        http.Response.Cookies.Append("jwt", token, new CookieOptions
        {
            HttpOnly = true,
            Secure = false,
            SameSite = SameSiteMode.Lax,
            Expires = DateTime.UtcNow.AddHours(24)
        });

        return Results.Ok(new { message = "Login successful" });
    }

    return Results.Unauthorized();
});

app.MapPost("/api/auth/logout", (HttpContext http) =>
{
    http.Response.Cookies.Delete("jwt");
    return Results.Ok(new { message = "Logged out" });
});

app.MapGet("/api/auth/me", [Authorize](ClaimsPrincipal user) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var role = user.FindFirst(ClaimTypes.Role)?.Value;
    return Results.Ok(new { Username = username, Role = role });
});

// POST create new game with file upload or JSON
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
        // Validate other required fields as needed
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
    return Results.Created($"/api/games/{game.GameId}", new {
        game.GameId,
        game.Name,
        game.ShortDescription,
        game.DetailedDescription,
        game.Price,
        game.Developer,
        game.Publisher,
        game.Categories,
        game.Tags,
        game.ReleaseDate,
        game.IsFeatured,
        game.IsPublished,
        headerImageUrl = game.HeaderImageUrl,
        backgroundImage = game.BackgroundImage
    });
});

// PUT update game with file upload or JSON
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
    return Results.Ok(new {
        game.GameId,
        game.Name,
        game.ShortDescription,
        game.DetailedDescription,
        game.Price,
        game.Developer,
        game.Publisher,
        game.Categories,
        game.Tags,
        game.ReleaseDate,
        game.IsFeatured,
        game.IsPublished,
        headerImageUrl = game.HeaderImageUrl,
        backgroundImage = game.BackgroundImage
    });
});

// GET all games
app.MapGet("/api/games", async (MainContext context) =>
{
    var games = await context.Games
        .OrderByDescending(g => g.GameId)
        .Select(game => new {
            game.GameId,
            game.Name,
            game.ShortDescription,
            game.DetailedDescription,
            game.Price,
            game.Developer,
            game.Publisher,
            game.Categories,
            game.Tags,
            game.ReleaseDate,
            game.IsFeatured,
            game.IsPublished,
            headerImageUrl = game.HeaderImageUrl,
            backgroundImage = game.BackgroundImage
        })
        .ToListAsync();
    return Results.Ok(games);
});

// GET game by ID
app.MapGet("/api/games/{id:int}", async (int id, MainContext context) =>
{
    var game = await context.Games.FirstOrDefaultAsync(g => g.GameId == id && g.IsPublished);
    return game is not null ? Results.Ok(game) : Results.NotFound();
});

// ✅ DELETE game
app.MapDelete("/api/games/{id:int}", [Authorize(Roles = "Admin")] async (int id, MainContext context) =>
{
    var game = await context.Games.FindAsync(id);
    return Results.Ok(new { message = "Game deleted successfully" });
});

app.Run();

public record LoginRequest(string Username, string Password);
