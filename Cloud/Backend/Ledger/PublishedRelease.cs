#nullable enable
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Golfie.Economy;

[Table("golfie_releases")]
internal sealed class PublishedRelease
{
    [Key, Column("version"), DatabaseGenerated(DatabaseGeneratedOption.None)]
    public required int Version { get; init; }

    [Column("scope")]
    public required string Scope { get; init; }

    [Column("economy_json")]
    public required string EconomyJson { get; init; }

    [Column("courses_json")]
    public required string CoursesJson { get; init; }
}
