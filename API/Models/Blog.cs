using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace API.Models
{
    /// <summary>
    /// Represents a blog that can contain multiple posts
    /// </summary>
    public class Blog
    {
        /// <summary>
        /// Primary key for the Blog
        /// </summary>
        public int BlogId { get; set; }

        /// <summary>
        /// The name/title of the blog
        /// </summary>
        [Required(ErrorMessage = "Blog title is required")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Title must be between 3 and 100 characters")]
        [Column(TypeName = "NVARCHAR(100)")]
        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// Brief description of what the blog is about
        /// </summary>
        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters")]
        [Column(TypeName = "NVARCHAR(500)")]
        public string? Description { get; set; }
        

        /// <summary>
        /// When this blog was created
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// When this blog was last modified
        /// </summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Whether this blog is currently active/visible
        /// </summary>
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Collection of posts that belong to this blog
        /// </summary>
        public ICollection<Post> Posts { get; set; } = new List<Post>();
    }
}