using Microsoft.EntityFrameworkCore;

namespace SkillPledgeVFBJ1.Data;

public sealed class PostgreSqlApplicationDbContext(
    DbContextOptions<PostgreSqlApplicationDbContext> options)
    : ApplicationDbContext(options);
