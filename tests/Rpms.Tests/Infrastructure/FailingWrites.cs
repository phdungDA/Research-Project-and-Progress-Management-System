using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Tests.Infrastructure;

public static class FailingWrites
{
    /// <summary>
    /// Runs the request while a temporary CHECK constraint makes a write fail inside the database, to prove that
    /// nothing of the operation is kept (AGENTS.md section 9).
    /// </summary>
    /// <param name="factory">The factory whose database gets the constraint.</param>
    /// <param name="table">Table name; a constant of the calling test, never input.</param>
    /// <param name="condition">The condition new rows must meet; a constant of the calling test, never input.</param>
    /// <param name="act">The request to send.</param>
    public static async Task<HttpResponseMessage> WhileFailingAsync(
        this RpmsApiFactory factory, string table, string condition, Func<Task<HttpResponseMessage>> act)
    {
        await ExecuteAsync(factory, $"ALTER TABLE [{table}] WITH NOCHECK ADD CONSTRAINT CK_Test_Fail CHECK ({condition})");
        try
        {
            return await act();
        }
        finally
        {
            await ExecuteAsync(factory, $"ALTER TABLE [{table}] DROP CONSTRAINT CK_Test_Fail");
        }
    }

    private static async Task ExecuteAsync(RpmsApiFactory factory, string sql)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RpmsDbContext>().Database.ExecuteSqlRawAsync(sql);
    }
}
