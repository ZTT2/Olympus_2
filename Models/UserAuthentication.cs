using System;
using System.Data;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models;

public static class UserAuthentication
{
    public static bool TryLogin(string username, string password, string type)
    {

        try
        {
            using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
            var passw = "";
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                    SELECT *
                    FROM Users
                    WHERE Username = $username
                """;
            command.Parameters.AddWithValue("$username", username);
            using var reader = command.ExecuteReader();


            while (reader.Read())
            {
                passw = reader.IsDBNull("Password") ? null : reader.GetString("Password");
                ;
                if (passw == password)
                {
                    GlobalConfig.currentUser.UserId = reader.IsDBNull(reader.GetOrdinal("ID")) ? 
                        null : 
                        reader.GetInt32(reader.GetOrdinal("ID"));
                    GlobalConfig.currentUser.Username = username;
                    GlobalConfig.currentUser.AccessLevel = reader.IsDBNull(reader.GetOrdinal("AccessLevel")) ? 
                        null : 
                        reader.GetInt32(reader.GetOrdinal("AccessLevel"));
                    GlobalConfig.currentUser.FirstName =
                        reader.IsDBNull(reader.GetOrdinal("FirstName")) ? 
                            null : 
                            reader.GetString(reader.GetOrdinal("FirstName"));
                    GlobalConfig.currentUser.LastName =
                        reader.IsDBNull(reader.GetOrdinal("LastName")) ? 
                            null : 
                            reader.GetString(reader.GetOrdinal("LastName"));
                    GlobalConfig.currentUser.Title = reader.IsDBNull(reader.GetOrdinal("Title")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("Title"));
                    GlobalConfig.currentUser.Role = reader.IsDBNull(reader.GetOrdinal("Role")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("Role"));
                    GlobalConfig.currentUser.AvatarPath =
                        reader.IsDBNull(reader.GetOrdinal("Photopath")) ? 
                            null : 
                            reader.GetString(reader.GetOrdinal("Photopath"));
                    GlobalConfig.currentUser.AddressLine1 = reader.IsDBNull(reader.GetOrdinal("AddressLine1")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("AddressLine1"));
                    GlobalConfig.currentUser.AddressLine2 = reader.IsDBNull(reader.GetOrdinal("AddressLine2")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("AddressLine2"));
                    GlobalConfig.currentUser.City =reader.IsDBNull(reader.GetOrdinal("City")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("City"));
                    GlobalConfig.currentUser.State = reader.IsDBNull(reader.GetOrdinal("State")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("State"));
                    GlobalConfig.currentUser.ZIP = reader.IsDBNull(reader.GetOrdinal("ZIP")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("ZIP"));
                    GlobalConfig.currentUser.EMail = reader.IsDBNull(reader.GetOrdinal("Email")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("Email"));
                    GlobalConfig.currentUser.PhoneNumber = reader.IsDBNull(reader.GetOrdinal("Phone")) ? 
                        null : 
                        reader.GetString(reader.GetOrdinal("Phone"));
                    return true;
                }
               
                    return false;

            }

            connection.Close();
        }
        catch (SqliteException e)
        {
            Console.WriteLine(e.Message);

            return false;
        }

        return false;
    }
}