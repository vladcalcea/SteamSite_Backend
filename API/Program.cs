using API.Context;
using API.Features.Games.Models;
using API.Features.Users.Models;
using API.Features.Friends.Models;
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
        policy.WithOrigins("http://localhost:5173")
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
            ctx.Context.Response.Headers.Append("Access-Control-Allow-Origin", "http://localhost:5173");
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
            TrailerUrl = form["trailerUrl"], 
        };

        var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
        if (!Directory.Exists(uploadsFolder))
            Directory.CreateDirectory(uploadsFolder);

        var headerFile = form.Files["headerImage"];
        if (headerFile != null && headerFile.Length > 0)
        {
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
            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(backgroundFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await backgroundFile.CopyToAsync(stream);
            }
            backgroundImageFileName = fileName;
        }
        
        // ✅ FIX START: Process multiple carousel images
        var carouselImageUrls = new List<string>();
        var carouselFiles = request.Form.Files.GetFiles("gameImages"); // Use the key from the frontend
        
        foreach (var file in carouselFiles)
        {
            if (file.Length > 0)
            {
                var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
                var filePath = Path.Combine(uploadsFolder, fileName);
                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }
                carouselImageUrls.Add($"/images/{fileName}"); // Add the relative path to the list
            }
        }
        
        // Join the list of paths into a single comma-separated string for the database
        game.CarouselImageUrls = string.Join(",", carouselImageUrls);
        // ✅ FIX END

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
        // ... (JSON update logic remains the same)
    }
    else
    {
        var form = await request.ReadFormAsync();
        // ... (all other form field updates remain the same)
        game.Name = form["name"];
        game.ShortDescription = form["shortDescription"];
        // ... etc ...
        game.IsPublished = form["isPublished"] == "true";
        game.TrailerUrl = form["trailerUrl"];

        var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
        if (!Directory.Exists(uploadsFolder))
            Directory.CreateDirectory(uploadsFolder);

        var headerFile = form.Files["headerImage"];
        if (headerFile != null && headerFile.Length > 0)
        {
            // ... (header file logic)
            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(headerFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create)) { await headerFile.CopyToAsync(stream); }
            game.HeaderImageUrl = $"/images/{fileName}";
        }

        var backgroundFile = form.Files["backgroundImage"];
        if (backgroundFile != null && backgroundFile.Length > 0)
        {
            // ... (background file logic)
            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(backgroundFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create)) { await backgroundFile.CopyToAsync(stream); }
            game.BackgroundImage = $"/images/{fileName}";
        }

        // ✅ FIX START: Process multiple carousel images on update
        var carouselFiles = request.Form.Files.GetFiles("gameImages");
        if (carouselFiles.Any()) // Only overwrite if new images are uploaded
        {
            var carouselImageUrls = new List<string>();
            foreach (var file in carouselFiles)
            {
                if (file.Length > 0)
                {
                    var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
                    var filePath = Path.Combine(uploadsFolder, fileName);
                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await file.CopyToAsync(stream);
                    }
                    carouselImageUrls.Add($"/images/{fileName}");
                }
            }
            game.CarouselImageUrls = string.Join(",", carouselImageUrls);
        }
        // ✅ FIX END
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

    if (game is null)
    {
        return Results.NotFound();
    }

    // Convert the comma-separated string into an array of URLs for the frontend.
    var carouselImages = game.CarouselImageUrls?
        .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
        .Select(url => url.Trim())
        .ToList() ?? new List<string>();

    // Return an anonymous object (DTO-like structure) that includes the new fields
    var gameDetails = new
    {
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
        game.HeaderImageUrl,
        game.BackgroundImage,
        // The frontend expects a field named 'trailerUrl'
        game.TrailerUrl, 
        // The frontend expects an array named 'gameImages'
        gameImages = carouselImages 
    };

    return Results.Ok(gameDetails);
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

//
// 🔹 FRIENDS ENDPOINTS
//

// ✅ Send a friend request
app.MapPost("/api/friends/add/{friendUsername}", [Authorize] async (string friendUsername, ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var sender = await context.Users.FirstOrDefaultAsync(u => u.Username == username);
    var receiver = await context.Users.FirstOrDefaultAsync(u => u.Username == friendUsername);

    if (sender == null || receiver == null)
        return Results.NotFound(new { error = "User not found" });

    if (sender.Id == receiver.Id)
        return Results.BadRequest(new { error = "You cannot add yourself" });

    // Check if already friends or request exists
    var exists = await context.Friendships.AnyAsync(f =>
        (f.UserId == sender.Id && f.FriendId == receiver.Id) ||
        (f.UserId == receiver.Id && f.FriendId == sender.Id));

    if (exists)
        return Results.BadRequest(new { error = "Friend request already exists or you are already friends" });

    var friendship = new Friendship
    {
        UserId = sender.Id,
        FriendId = receiver.Id,
        Status = "Pending",
        CreatedAt = DateTime.UtcNow
    };

    context.Friendships.Add(friendship);
    await context.SaveChangesAsync();

    return Results.Ok(new { message = "Friend request sent" });
});

// ✅ Accept friend request
app.MapPost("/api/friends/accept/{requestId}", [Authorize] async (int requestId, ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    var request = await context.Friendships.FirstOrDefaultAsync(f => f.Id == requestId && f.FriendId == me.Id && f.Status == "Pending");
    if (request == null)
        return Results.NotFound(new { error = "Friend request not found" });

    request.Status = "Accepted";
    request.CreatedAt = DateTime.UtcNow; // set as "since"

    await context.SaveChangesAsync();
    return Results.Ok(new { message = "Friend request accepted" });
});

// ✅ Reject/Cancel friend request
app.MapPost("/api/friends/reject/{requestId}", [Authorize] async (int requestId, ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    // 🔑 CRITICAL FIX: Allow deletion if the current user is the RECEIVER (to reject) OR the SENDER (to cancel)
    var request = await context.Friendships
        .FirstOrDefaultAsync(f => 
            f.Id == requestId && 
            f.Status == "Pending" &&
            (f.FriendId == me.Id || f.UserId == me.Id)); // Allow both receiver (FriendId) and sender (UserId)

    if (request == null)
    {
        // Use Bad Request if ID is provided but logic fails (e.g., not pending, or not yours)
        return Results.BadRequest(new { error = "Friend request not found, is not pending, or you do not have permission to modify it." });
    }

    context.Friendships.Remove(request);
    await context.SaveChangesAsync();

    // Determine the action for the message based on who the user is
    string message = (request.FriendId == me.Id) ? "Friend request declined" : "Friend request cancelled";
    return Results.Ok(new { message = message });
});

// ✅ Remove a friend (unfriend)
app.MapPost("/api/friends/remove/{friendUsername}", [Authorize] async (string friendUsername, ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == username);
    var friend = await context.Users.FirstOrDefaultAsync(u => u.Username == friendUsername);

    if (friend == null)
        return Results.NotFound(new { error = "User not found" });

    var friendship = await context.Friendships.FirstOrDefaultAsync(f =>
        (f.UserId == me.Id && f.FriendId == friend.Id) ||
        (f.UserId == friend.Id && f.FriendId == me.Id));

    if (friendship == null)
        return Results.BadRequest(new { error = "Not friends" });

    context.Friendships.Remove(friendship);
    await context.SaveChangesAsync();

    return Results.Ok(new { message = "Friend removed" });
});

// ✅ Get my friends list
app.MapGet("/api/friends", [Authorize] async (ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    var friends = await context.Friendships
        .Where(f => (f.UserId == me.Id || f.FriendId == me.Id) && f.Status == "Accepted")
        .Include(f => f.User)
        .Include(f => f.Friend)
        .Select(f => new
        {
            Id = f.Id,
            Username = f.UserId == me.Id ? f.Friend.Username : f.User.Username,
            Since = f.CreatedAt
        })
        .ToListAsync();

    return Results.Ok(friends);
});

// ✅ Get pending requests (incoming)
app.MapGet("/api/friends/pending", [Authorize] async (ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    var pending = await context.Friendships
        .Where(f => f.FriendId == me.Id && f.Status == "Pending")
        .Include(f => f.User)
        .Select(f => new
        {
            Id = f.Id,
            From = f.User.Username,
            SentAt = f.CreatedAt
        })
        .ToListAsync();

    return Results.Ok(pending);
});

// ✅ Get sent requests (outgoing)
app.MapGet("/api/friends/sent", [Authorize] async (ClaimsPrincipal user, MainContext context) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    var sent = await context.Friendships
        .Where(f => f.UserId == me.Id && f.Status == "Pending")
        .Include(f => f.Friend)
        .Select(f => new
        {
            Id = f.Id,
            To = f.Friend.Username,
            SentAt = f.CreatedAt
        })
        .ToListAsync();

    return Results.Ok(sent);
});

// ✅ Check relationship status with another user
app.MapGet("/api/friends/status/{username}", [Authorize] async (string username, ClaimsPrincipal user, MainContext context) =>
{
    var currentUsername = user.FindFirst(ClaimTypes.Name)?.Value;
    var me = await context.Users.FirstOrDefaultAsync(u => u.Username == currentUsername);
    var other = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    if (other == null) return Results.NotFound(new { error = "User not found" });

    var friendship = await context.Friendships.FirstOrDefaultAsync(f =>
        (f.UserId == me.Id && f.FriendId == other.Id) ||
        (f.UserId == other.Id && f.FriendId == me.Id));

    if (friendship == null)
        return Results.Ok(new { status = "none" });

    if (friendship.Status == "Accepted")
        return Results.Ok(new { status = "friends", since = friendship.CreatedAt });

    if (friendship.Status == "Pending")
    {
        if (friendship.UserId == me.Id)
            return Results.Ok(new { status = "pending", sentByMe = true, requestId = friendship.Id });

        return Results.Ok(new { status = "pending", sentByMe = false, requestId = friendship.Id });
    }

    return Results.Ok(new { status = "none" });
});


//
// 🔹 PUBLIC PROFILE (by username)
//
app.MapGet("/api/users/{username}", [Authorize] async (string username, MainContext context) =>
{
    var profile = await context.Users
        .Where(u => u.Username == username)
        .Select(u => new 
        {
            u.Username,
            u.Bio 
            // 🔑 IMPORTANT: Do NOT include Email, Role, or PasswordHash here for security.
        })
        .FirstOrDefaultAsync();

    if (profile == null)
    {
        return Results.NotFound(new { error = "User not found" });
    }

    return Results.Ok(profile);
});

//
// 🔹 USER'S PUBLIC GAME LIBRARY (by username)
//
app.MapGet("/api/users/{username}/games", [Authorize] async (string username, MainContext context) =>
{
    var userEntity = await context.Users.FirstOrDefaultAsync(u => u.Username == username);

    if (userEntity == null)
    {
        return Results.NotFound(new { error = "User not found" });
    }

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

app.Run();

//
// 🔹 RECORD TYPES
//
public record RegisterRequest(string Username, string Email, string Password, string ConfirmPassword);
public record LoginRequest(string Username, string Password);
public record AddGameRequest(int GameId);