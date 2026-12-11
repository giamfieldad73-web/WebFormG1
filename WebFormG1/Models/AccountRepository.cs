using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Collections.Generic;

namespace WebFormG1.Models
{
    public class AccountRepository
    {
        private readonly string connectionString = ConfigurationManager.ConnectionStrings["AccountDemo"].ConnectionString;

        public int? FindLoginId(string username, string password)
        {
            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand("SELECT LoginId FROM dbo.Login WHERE Username = @Username AND Password = @Password", connection))
            {
                command.Parameters.AddWithValue("@Username", username);
                command.Parameters.AddWithValue("@Password", password);
                connection.Open();

                var result = command.ExecuteScalar();
                return result == null ? (int?)null : Convert.ToInt32(result);
            }
        }

        public IList<AccountSummaryModel> GetAccounts()
        {
            var accounts = new List<AccountSummaryModel>();

            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(@"
                SELECT l.LoginId, l.Username, r.FirstName, r.LastName
                FROM dbo.Login AS l
                LEFT JOIN dbo.Registration AS r ON r.LoginId = l.LoginId
                ORDER BY l.Username", connection))
            {
                connection.Open();
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        accounts.Add(new AccountSummaryModel
                        {
                            LoginId = Convert.ToInt32(reader["LoginId"]),
                            Username = reader["Username"].ToString(),
                            FirstName = reader["FirstName"] == DBNull.Value ? "" : reader["FirstName"].ToString(),
                            LastName = reader["LastName"] == DBNull.Value ? "" : reader["LastName"].ToString()
                        });
                    }
                }
            }

            return accounts;
        }

        public AccountDetailsModel GetAccountDetails(int loginId)
        {
            AccountDetailsModel account = null;

            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(@"
                SELECT l.LoginId, l.Username, r.FirstName, r.MiddleName, r.LastName,
                       r.Birthday, r.Address, r.Barangay, r.Municipality
                FROM dbo.Login AS l
                LEFT JOIN dbo.Registration AS r ON r.LoginId = l.LoginId
                WHERE l.LoginId = @LoginId", connection))
            {
                command.Parameters.AddWithValue("@LoginId", loginId);
                connection.Open();

                using (var reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        account = new AccountDetailsModel
                        {
                            LoginId = Convert.ToInt32(reader["LoginId"]),
                            Username = reader["Username"].ToString(),
                            FirstName = ToNullableString(reader["FirstName"]),
                            MiddleName = ToNullableString(reader["MiddleName"]),
                            LastName = ToNullableString(reader["LastName"]),
                            Birthday = reader["Birthday"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(reader["Birthday"]),
                            Address = ToNullableString(reader["Address"]),
                            Barangay = ToNullableString(reader["Barangay"]),
                            Municipality = ToNullableString(reader["Municipality"]),
                            HasRegistration = reader["FirstName"] != DBNull.Value
                        };
                    }
                }
            }

            return account;
        }

        private static string ToNullableString(object value)
        {
            return value == DBNull.Value ? null : value.ToString();
        }

        public void DeleteAccount(int loginId)
        {
            using (var connection = new SqlConnection(connectionString))
            {
                connection.Open();
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        DeleteRelatedRows(connection, transaction, "PasswordRecovery", loginId);
                        DeleteRelatedRows(connection, transaction, "Registration", loginId);

                        using (var command = new SqlCommand("DELETE FROM dbo.Login WHERE LoginId = @LoginId", connection, transaction))
                        {
                            command.Parameters.AddWithValue("@LoginId", loginId);
                            command.ExecuteNonQuery();
                        }

                        transaction.Commit();
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
        }

        private static void DeleteRelatedRows(SqlConnection connection, SqlTransaction transaction, string tableName, int loginId)
        {
            using (var command = new SqlCommand("DELETE FROM dbo." + tableName + " WHERE LoginId = @LoginId", connection, transaction))
            {
                command.Parameters.AddWithValue("@LoginId", loginId);
                command.ExecuteNonQuery();
            }
        }

        public int CreateLogin(SignUpModel model)
        {
            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(@"
                INSERT INTO dbo.Login (Username, Password)
                VALUES (@Username, @Password);
                SELECT CAST(SCOPE_IDENTITY() AS INT);", connection))
            {
                command.Parameters.AddWithValue("@Username", model.Username);
                command.Parameters.AddWithValue("@Password", model.Password);
                connection.Open();
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }

        public RegisterModel GetRegistration(int loginId, string username)
        {
            var model = new RegisterModel { Username = username };

            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(@"
                SELECT FirstName, MiddleName, LastName, Birthday, Address, Barangay, Municipality
                FROM dbo.Registration
                WHERE LoginId = @LoginId", connection))
            {
                command.Parameters.AddWithValue("@LoginId", loginId);
                connection.Open();

                using (var reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        model.FirstName = reader["FirstName"].ToString();
                        model.MiddleName = reader["MiddleName"] == DBNull.Value ? null : reader["MiddleName"].ToString();
                        model.LastName = reader["LastName"].ToString();
                        model.Birthday = Convert.ToDateTime(reader["Birthday"]);
                        model.Address = reader["Address"].ToString();
                        model.Barangay = reader["Barangay"].ToString();
                        model.Municipality = reader["Municipality"].ToString();
                    }
                }
            }

            return model;
        }

        public bool UsernameExists(string username)
        {
            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand("SELECT COUNT(1) FROM dbo.Login WHERE Username = @Username", connection))
            {
                command.Parameters.AddWithValue("@Username", username);
                connection.Open();
                return Convert.ToInt32(command.ExecuteScalar()) > 0;
            }
        }

        public int CreateAccount(RegisterModel model)
        {
            using (var connection = new SqlConnection(connectionString))
            {
                connection.Open();
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        var loginId = InsertLogin(connection, transaction, model);
                        InsertRegistration(connection, transaction, loginId, model);
                        transaction.Commit();
                        return loginId;
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
        }

        public void UpdateAccount(RegisterModel model, int loginId)
        {
            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(@"
                IF EXISTS (SELECT 1 FROM dbo.Registration WHERE LoginId = @LoginId)
                BEGIN
                    UPDATE dbo.Registration
                    SET FirstName = @FirstName, MiddleName = @MiddleName, LastName = @LastName,
                        Birthday = @Birthday, Address = @Address, Barangay = @Barangay, Municipality = @Municipality
                    WHERE LoginId = @LoginId
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.Registration
                        (LoginId, FirstName, MiddleName, LastName, Birthday, Address, Barangay, Municipality)
                    VALUES
                        (@LoginId, @FirstName, @MiddleName, @LastName, @Birthday, @Address, @Barangay, @Municipality)
                END", connection))
            {
                AddRegistrationParameters(command, model);
                command.Parameters.AddWithValue("@LoginId", loginId);
                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        private static int InsertLogin(SqlConnection connection, SqlTransaction transaction, RegisterModel model)
        {
            using (var command = new SqlCommand(@"
                INSERT INTO dbo.Login (Username, Password)
                VALUES (@Username, @Password);
                SELECT CAST(SCOPE_IDENTITY() AS INT);", connection, transaction))
            {
                command.Parameters.AddWithValue("@Username", model.Username);
                command.Parameters.AddWithValue("@Password", model.Password);
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }

        private static void InsertRegistration(SqlConnection connection, SqlTransaction transaction, int loginId, RegisterModel model)
        {
            using (var command = new SqlCommand(@"
                INSERT INTO dbo.Registration
                    (LoginId, FirstName, MiddleName, LastName, Birthday, Address, Barangay, Municipality)
                VALUES
                    (@LoginId, @FirstName, @MiddleName, @LastName, @Birthday, @Address, @Barangay, @Municipality)", connection, transaction))
            {
                command.Parameters.AddWithValue("@LoginId", loginId);
                AddRegistrationParameters(command, model);
                command.ExecuteNonQuery();
            }
        }

        private static void AddRegistrationParameters(SqlCommand command, RegisterModel model)
        {
            command.Parameters.AddWithValue("@FirstName", model.FirstName);
            command.Parameters.AddWithValue("@MiddleName", (object)model.MiddleName ?? DBNull.Value);
            command.Parameters.AddWithValue("@LastName", model.LastName);
            command.Parameters.AddWithValue("@Birthday", model.Birthday.Value);
            command.Parameters.AddWithValue("@Address", model.Address);
            command.Parameters.AddWithValue("@Barangay", model.Barangay);
            command.Parameters.AddWithValue("@Municipality", model.Municipality);
        }
    }
}