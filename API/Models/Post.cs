using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace API.Models
{
    /// <summary>
    /// Represents a single blog post within a blog
    /// </summary>
    public class Post
    {
        /// <summary>
        /// Primary key for the Post
        /// </summary>
        public int PostId { get; set; }

        /// <summary>
        /// The title of the blog post
        /// </summary>
        [Required(ErrorMessage = "Post title is required")]
        [StringLength(200, MinimumLength = 5, ErrorMessage = "Title must be between 5 and 200 characters")]
        [Column(TypeName = "NVARCHAR(200)")]
        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// Brief summary or excerpt of the post content
        /// </summary>
        [StringLength(300, ErrorMessage = "Summary cannot exceed 300 characters")]
        [Column(TypeName = "NVARCHAR(300)")]
        public string? Summary { get; set; }

        /// <summary>
        /// The main content/body of the blog post
        /// </summary>
        [Required(ErrorMessage = "Post content is required")]
        [Column(TypeName = "NTEXT")]
        public string Content { get; set; } = string.Empty;

        /// <summary>
        /// SEO-friendly URL slug for this post
        /// </summary>
        [StringLength(250, ErrorMessage = "Slug cannot exceed 250 characters")]
        [Column(TypeName = "NVARCHAR(250)")]
        public string? Slug { get; set; }

        /// <summary>
        /// When this post was created
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// When this post was last updated
        /// </summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// When this post should be/was published (allows for scheduled publishing)
        /// </summary>
        public DateTime? PublishedAt { get; set; }

        /// <summary>
        /// Whether this post is published and visible to readers
        /// </summary>
        public bool IsPublished { get; set; } = false;

        /// <summary>
        /// Comma-separated tags for categorizing the post
        /// </summary>
        [StringLength(200, ErrorMessage = "Tags cannot exceed 200 characters")]
        [Column(TypeName = "NVARCHAR(200)")]
        public string? Tags { get; set; }

        /// <summary>
        /// Foreign key linking this post to its parent blog
        /// </summary>
        [Required(ErrorMessage = "BlogId is required")]
        public int BlogId { get; set; }

        /// <summary>
        /// Navigation property to the parent blog
        /// </summary>
        public Blog? Blog { get; set; }
    }
}