using Core.Models;
using Microsoft.Data.Sqlite;
namespace Core.Services.Favorites;
public class FavoritesService
{

    private readonly string _connectionString = "Data Source=favorites.db";

    public FavoritesService()
    {
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText =
        @"
                CREATE TABLE IF NOT EXISTS Favorites (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Title TEXT NOT NULL,
                    Description TEXT
                );
            ";
        command.ExecuteNonQuery();
    }

    public void AddFavorite(string title, string description)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Favorites (Title, Description) VALUES (@title, @desc)";
        command.Parameters.AddWithValue("@title", title);
        command.Parameters.AddWithValue("@desc", description);
        command.ExecuteNonQuery();
    }

    public List<FavoriteItem> GetAllFavorites()
    {
        var list = new List<FavoriteItem>();
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Title, Description FROM Favorites";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new FavoriteItem
            {
                Id = reader.GetInt32(0),
                Title = reader.GetString(1),
                Description = reader.IsDBNull(2) ? "" : reader.GetString(2)
            });
        }
        return list;
    }

    public void UpdateFavorite(int id, string newTitle, string newDescription)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "UPDATE Favorites SET Title=@title, Description=@desc WHERE Id=@id";
        command.Parameters.AddWithValue("@title", newTitle);
        command.Parameters.AddWithValue("@desc", newDescription);
        command.Parameters.AddWithValue("@id", id);
        command.ExecuteNonQuery();
    }

    public void DeleteFavorite(int id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Favorites WHERE Id=@id";
        command.Parameters.AddWithValue("@id", id);
        command.ExecuteNonQuery();
    }

}