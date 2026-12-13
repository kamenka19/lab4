using Dapper;
using HelpDesk.Core.Entities;
using HelpDesk.Core.Interfaces;
using Npgsql;
namespace HelpDesk.Data
{
    public class EmployeeRepository : IEmployeeRepository
    {
        private readonly string _connectionString;

        public EmployeeRepository(string connectionString)
        {
            _connectionString = connectionString;
        }

        public async Task<Employee?> GetByIdAsync(int id)
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            const string sql = @"
            SELECT id AS Id, full_name AS FullName, position AS Position, 
                   department AS Department, is_deleted AS IsDeleted
            FROM employees
            WHERE id = @Id AND is_deleted = false;";
            return await conn.QueryFirstOrDefaultAsync<Employee>(sql, new { Id = id });
        }

        public async Task<IEnumerable<Employee>> GetActiveAsync()
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            const string sql = @"
            SELECT id AS Id, full_name AS FullName, position AS Position, 
                   department AS Department, is_deleted AS IsDeleted
            FROM employees
            WHERE is_deleted = false
            ORDER BY full_name;";
            return await conn.QueryAsync<Employee>(sql);
        }

        public async Task SoftDeleteAsync(int id)
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            const string sql = "UPDATE employees SET is_deleted = true WHERE id = @Id;";
            await conn.ExecuteAsync(sql, new { Id = id }, tx);

            await tx.CommitAsync();
        }
    }
}
