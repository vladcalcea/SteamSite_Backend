using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace API.Features.Games.Models
{
    /// <summary>
    /// Represents a game in the Steam-like platform
    /// </summary>
    public class Game
    {
        /// <summary>
        /// Primary key for the Game
        /// </summary>
        public int GameId { get; set; }

        /// <summary>
        /// Name of the game
        /// </summary>
        [Required(ErrorMessage = "Game name is required")]
        [StringLength(100, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 200 characters")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Short description of the game
        /// </summary>
        [StringLength(500, ErrorMessage = "Short description cannot exceed 500 characters")]
        public string? ShortDescription { get; set; }

        /// <summary>
        /// Detailed description of the game
        /// </summary>
        [Column(TypeName = "NTEXT")]
        public string? DetailedDescription { get; set; }

        /// <summary>
        /// Game price in USD
        /// </summary>
        [Range(0, 999.99, ErrorMessage = "Price must be between 0 and 999.99")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }

        /// <summary>
        /// Game developer/publisher
        /// </summary>
        [StringLength(200)]
        public string? Developer { get; set; }

        /// <summary>
        /// Game publisher
        /// </summary>
        [StringLength(200)]
        public string? Publisher { get; set; }

        /// <summary>
        /// Release date
        /// </summary>
        public DateTime? ReleaseDate { get; set; }

        /// <summary>
        /// Game categories (comma-separated)
        /// </summary>
        [StringLength(500)]
        public string? Categories { get; set; }

        /// <summary>
        /// Game tags (comma-separated)
        /// </summary>
        [StringLength(500)]
        public string? Tags { get; set; }

        /// <summary>
        /// Main header image URL
        /// </summary>
        [StringLength(500)]
        public string? HeaderImageUrl { get; set; }

        /// <summary>
        /// Background image URL
        /// </summary>
        [StringLength(500)]
        public string? BackgroundImage { get; set; }

        // 🆕 NEW FIELD 1: Video Trailer URL
        /// <summary>
        /// URL for the game's trailer (e.g., YouTube link)
        /// </summary>
        [StringLength(500)]
        public string? TrailerUrl { get; set; } // <--- ADD THIS

        // 🆕 NEW FIELD 2: Screenshot/Carousel Image URLs (as a comma-separated string)
        /// <summary>
        /// Comma-separated list of image URLs for the main carousel/screenshots.
        /// </summary>
        [StringLength(4000)] // Increased length to hold multiple URLs
        public string? CarouselImageUrls { get; set; } // <--- ADD THIS
        
        /// <summary>
        /// Whether game is currently featured
        /// </summary>
        public bool IsFeatured { get; set; } = false;

        /// <summary>
        /// Whether game is published/visible
        /// </summary>
        public bool IsPublished { get; set; } = true;

    }
}