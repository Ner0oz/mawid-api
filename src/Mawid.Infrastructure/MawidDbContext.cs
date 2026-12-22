using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure;

public class MawidDbContext(DbContextOptions<MawidDbContext> options) : DbContext(options);
