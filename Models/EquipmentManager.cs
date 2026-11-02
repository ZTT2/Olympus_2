using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models;

public class EquipmentManager
{
    public List<Sites> Subfacilities { get; set; }
    public List<Units> Units { get; set; }
    
    
    public List<Sites> GetSites()
    {
        List<Sites> _sites = new();
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                SELECT *
                FROM Sites
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            Sites sites = new();
            sites.SiteID = reader.IsDBNull(reader.GetOrdinal("ID")) ? 
                null : 
                reader.GetInt32(reader.GetOrdinal("ID"));
            sites.FacilityName = reader.IsDBNull(reader.GetOrdinal("FacilityName")) ? 
                null : 
                reader.GetString(reader.GetOrdinal("FacilityName"));
            sites.Name = reader.IsDBNull(reader.GetOrdinal("SiteName")) ? null : reader.GetString(reader.GetOrdinal("SiteName"));
            sites.AddressLine1 =  reader.IsDBNull(reader.GetOrdinal("AddressLine1")) ?  null : reader.GetString(reader.GetOrdinal("AddressLine1"));
            sites.AddressLine2 = reader.IsDBNull(reader.GetOrdinal("AddressLine2")) ?  null : reader.GetString(reader.GetOrdinal("AddressLine2"));
            sites.City = reader.IsDBNull(reader.GetOrdinal("City")) ?  null : reader.GetString(reader.GetOrdinal("City"));
            sites.State = reader.IsDBNull(reader.GetOrdinal("State")) ?  null : reader.GetString(reader.GetOrdinal("State"));
            sites.ZIP = reader.IsDBNull(reader.GetOrdinal("ZIP")) ?  null : reader.GetString(reader.GetOrdinal("ZIP"));
            sites.PhotoPath = reader.IsDBNull(reader.GetOrdinal("Photopath")) ?  null : reader.GetString(reader.GetOrdinal("Photopath"));
            sites.Shortcode = reader.IsDBNull(reader.GetOrdinal("Shortcode")) ?  null : reader.GetString(reader.GetOrdinal("Shortcode"));
            sites.CurrentTestStatus = reader.IsDBNull(reader.GetOrdinal("CurrentTestStatus")) ?  null : reader.GetString(reader.GetOrdinal("CurrentTestStatus"));
            sites.Owner = reader.IsDBNull(reader.GetOrdinal("Owner")) ?  null : reader.GetString(reader.GetOrdinal("Owner"));
            
            _sites.Add(sites);
        }
        connection.Close();
        return _sites;
    }
    public List<Units> GetUnits()
    {
        List<Units> unitlist = new();
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                SELECT *
                FROM Units
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            Units units = new();
            units.id = reader.IsDBNull(reader.GetOrdinal("ID")) ? null : reader.GetInt32(reader.GetOrdinal("ID"));
            units.SiteID = reader.IsDBNull(reader.GetOrdinal("SiteID")) ? null : reader.GetInt32(reader.GetOrdinal("SiteID"));
            units.Modality = reader.IsDBNull(reader.GetOrdinal("Modality")) ? null : reader.GetString(reader.GetOrdinal("Modality"));
            units.Make = reader.IsDBNull(reader.GetOrdinal("Make")) ? null : reader.GetString(reader.GetOrdinal("Make"));
            units.Model = reader.IsDBNull(reader.GetOrdinal("Model")) ? null : reader.GetString(reader.GetOrdinal("Model"));
            units.SerialNumber = reader.IsDBNull(reader.GetOrdinal("SerialNumber")) ? null : reader.GetString(reader.GetOrdinal("SerialNumber"));
            units.ModelNumber = reader.IsDBNull(reader.GetOrdinal("ModelNumber")) ? null : reader.GetString(reader.GetOrdinal("ModelNumber"));
            units.LocalID = reader.IsDBNull(reader.GetOrdinal("LocalID")) ? null : reader.GetString(reader.GetOrdinal("LocalID"));
            units.Department = reader.IsDBNull(reader.GetOrdinal("Department")) ? null : reader.GetString(reader.GetOrdinal("Department"));
            units.PhotoPath = reader.IsDBNull(reader.GetOrdinal("Photopath")) ? null : reader.GetString(reader.GetOrdinal("Photopath"));
            units.Room = reader.IsDBNull(reader.GetOrdinal("Room")) ? null : reader.GetString(reader.GetOrdinal("Room"));
            units.LastTested = reader.IsDBNull(reader.GetOrdinal("LastTested")) ? null : reader.GetDateTime(reader.GetOrdinal("LastTested"));
            units.CurrentStatus = reader.IsDBNull(reader.GetOrdinal("CurrentStatus")) ? null : reader.GetString(reader.GetOrdinal("CurrentStatus"));
            units.Notes = reader.IsDBNull(reader.GetOrdinal("Notes")) ? null : reader.GetString(reader.GetOrdinal("Notes"));
            units.Owner = reader.IsDBNull(reader.GetOrdinal("Owner")) ? null : reader.GetString(reader.GetOrdinal("Owner"));
            unitlist.Add(units);
        }
        connection.Close();
        return unitlist;
    }

    public void DeleteSite(int? siteId)
    {
        if(siteId == null) return; 
        

        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                DELETE FROM Sites WHERE ID=$id
            """;
        command.Parameters.AddWithValue("$id", siteId);
        command.ExecuteNonQuery();
    }

    public void EditSite(Sites _site)
    {
        if(_site == null) return; 
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");;
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                UPDATE Sites 
                SET  FacilityName=$FacilityName,
                     SiteName=$name,
                     AddressLine1=$AL1,
                     AddressLine2=$AL2,
                     City=$City,
                     State=$State,
                     ZIP=$ZIP,
                     Photopath=$Photopath,
                     Shortcode=$Shortcode,
                     CurrentTestStatus=$CurrentTestStatus,
                     Owner=$Owner
                WHERE id=$sid
            """;
        command.Parameters.AddWithValue("$name", _site.Name  == null ? DBNull.Value : _site.Name);
        command.Parameters.AddWithValue("$AL1", _site.AddressLine1  == null ? DBNull.Value : _site.AddressLine1);
        command.Parameters.AddWithValue("$AL2", _site.AddressLine2  == null ? DBNull.Value : _site.AddressLine2);
        command.Parameters.AddWithValue("$City", _site.City  == null ? DBNull.Value : _site.City);
        command.Parameters.AddWithValue("$State", _site.State  == null ? DBNull.Value : _site.State);
        command.Parameters.AddWithValue("$ZIP", _site.ZIP  == null ? DBNull.Value : _site.ZIP);
        command.Parameters.AddWithValue("$Photopath", _site.PhotoPath  == null ? DBNull.Value : _site.PhotoPath);
        command.Parameters.AddWithValue("$CurrentTestStatus", _site.CurrentTestStatus  == null ? DBNull.Value : _site.CurrentTestStatus);
        command.Parameters.AddWithValue("$Shortcode", _site.Shortcode  == null ? DBNull.Value : _site.Shortcode);
        command.Parameters.AddWithValue("$FacilityName", _site.FacilityName  == null ? DBNull.Value : _site.FacilityName);
        command.Parameters.AddWithValue("$Owner", _site.Owner  == null ? DBNull.Value : _site.Owner);
        command.Parameters.AddWithValue("$sid", _site.SiteID  == null ? DBNull.Value : _site.SiteID);
        command.ExecuteNonQuery();
        
    }

    public void AddSite(Sites _site)
    {
        if(_site == null) return; 
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                INSERT INTO Sites (FacilityName,SiteName,AddressLine1,AddressLine2,City,State,ZIP,Photopath,CurrentTestStatus,Shortcode,Owner)
                SELECT  $FacilityName,$name,$AL1,$AL2,$City,$State,$ZIP,$Photopath,$CurrentTestStatus,$Shortcode,$Owner
                WHERE NOT EXISTS  (SELECT 1 FROM Sites WHERE SiteName=$name)
            """;
        command.Parameters.AddWithValue("$name", _site.Name  == null ? DBNull.Value : _site.Name);
        command.Parameters.AddWithValue("$AL1", _site.AddressLine1  == null ? DBNull.Value : _site.AddressLine1);
        command.Parameters.AddWithValue("$AL2", _site.AddressLine2  == null ? DBNull.Value : _site.AddressLine2);
        command.Parameters.AddWithValue("$City", _site.City  == null ? DBNull.Value : _site.City);
        command.Parameters.AddWithValue("$State", _site.State  == null ? DBNull.Value : _site.State);
        command.Parameters.AddWithValue("$ZIP", _site.ZIP  == null ? DBNull.Value : _site.ZIP);
        command.Parameters.AddWithValue("$Photopath", _site.PhotoPath  == null ? DBNull.Value : _site.PhotoPath);
        command.Parameters.AddWithValue("$CurrentTestStatus", _site.CurrentTestStatus  == null ? DBNull.Value : _site.CurrentTestStatus);
        command.Parameters.AddWithValue("$Shortcode", _site.Shortcode  == null ? DBNull.Value : _site.Shortcode);
        command.Parameters.AddWithValue("$FacilityName", _site.FacilityName  == null ? DBNull.Value : _site.FacilityName);
        command.Parameters.AddWithValue("$Owner", _site.Owner  == null ? DBNull.Value : _site.Owner);
        command.ExecuteNonQuery();
    }
    
    public void DeleteUnit(int? unitID)
    {
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                DELETE FROM Units WHERE ID=$id
            """;
        command.Parameters.AddWithValue("$id", unitID);
        command.ExecuteNonQuery();
    }

    public void EditUnit(Units _unit)
    {
        if(_unit == null) return; 
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");;
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                UPDATE Units 
                SET  SiteID=$SiteID,
                     Modality=$Modality,
                     Make=$Make,
                     Model=$Model,
                     SerialNumber=$SerialNumber,
                     ModelNumber=$ModelNumber,
                     LocalID=$LocalID,
                     Department=$Department,
                     Photopath=$Photopath,
                     Room=$Room,
                     Notes=$Notes,
                     Owner=$Owner
                WHERE ID=$ID
            """;
        command.Parameters.AddWithValue("SiteID", _unit.SiteID == null ? DBNull.Value : _unit.SiteID);
        command.Parameters.AddWithValue("Modality", _unit.Modality == null ? DBNull.Value : _unit.Modality);
        command.Parameters.AddWithValue("Make", _unit.Make == null ? DBNull.Value : _unit.Make);
        command.Parameters.AddWithValue("Model", _unit.Model == null ? DBNull.Value : _unit.Model);
        command.Parameters.AddWithValue("SerialNumber", _unit.SerialNumber == null ? DBNull.Value : _unit.SerialNumber);
        command.Parameters.AddWithValue("ModelNumber", _unit.ModelNumber == null ? DBNull.Value : _unit.ModelNumber);
        command.Parameters.AddWithValue("LocalID", _unit.LocalID == null ? DBNull.Value : _unit.LocalID);
        command.Parameters.AddWithValue("Department", _unit.Department == null ? DBNull.Value : _unit.Department);
        command.Parameters.AddWithValue("Photopath", _unit.PhotoPath == null ? DBNull.Value : _unit.PhotoPath);
        command.Parameters.AddWithValue("Room", _unit.Room == null ? DBNull.Value : _unit.Room);
        command.Parameters.AddWithValue("Notes", _unit.Notes == null ? DBNull.Value : _unit.Notes);
        command.Parameters.AddWithValue("Owner", _unit.Owner == null ? DBNull.Value : _unit.Owner);
        command.Parameters.AddWithValue("ID", _unit.id == null ? DBNull.Value : _unit.id);
        command.ExecuteNonQuery();
        
    }
    public void AddUnit(Units _unit)
    {
        if(_unit == null) return; 
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
                INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner) 
                SELECT $SiteID,$Modality,$Make,$Model,$SerialNumber,$ModelNumber,$LocalID,$Department,$Photopath,$Room,$LastTested,$CurrentStatus,$Notes,$Owner
                WHERE NOT EXISTS  (SELECT 1 FROM Units WHERE SerialNumber=$SerialNumber)
            """;
        command.Parameters.AddWithValue("SiteID", _unit.SiteID == null ? DBNull.Value : _unit.SiteID);
        command.Parameters.AddWithValue("Modality", _unit.Modality == null ? DBNull.Value : _unit.Modality);
        command.Parameters.AddWithValue("Make", _unit.Make == null ? DBNull.Value : _unit.Make);
        command.Parameters.AddWithValue("Model", _unit.Model == null ? DBNull.Value : _unit.Model);
        command.Parameters.AddWithValue("SerialNumber", _unit.SerialNumber == null ? DBNull.Value : _unit.SerialNumber);
        command.Parameters.AddWithValue("ModelNumber", _unit.ModelNumber == null ? DBNull.Value : _unit.ModelNumber); 
        command.Parameters.AddWithValue("LocalID", _unit.LocalID == null ? DBNull.Value : _unit.LocalID);
        command.Parameters.AddWithValue("Department", _unit.Department == null ? DBNull.Value : _unit.Department);
        command.Parameters.AddWithValue("Photopath", _unit.PhotoPath == null ? DBNull.Value : _unit.PhotoPath);
        command.Parameters.AddWithValue("Room", _unit.Room == null ? DBNull.Value : _unit.Room);
        command.Parameters.AddWithValue("LastTested", _unit.LastTested == null ? DBNull.Value : _unit.LastTested);
        command.Parameters.AddWithValue("CurrentStatus", _unit.CurrentStatus == null ? DBNull.Value : _unit.CurrentStatus);
        command.Parameters.AddWithValue("Notes", _unit.Notes == null ? DBNull.Value : _unit.Notes);
        command.Parameters.AddWithValue("Owner", _unit.Owner == null ? DBNull.Value : _unit.Owner);
        command.ExecuteNonQuery();
    }
    
    public void createTables()
    {
        string createSitesTableSQL = """
                                     CREATE TABLE IF NOT EXISTS Sites (
                                         ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                         FacilityName  TEXT NOT NULL,
                                         SiteName  TEXT NOT NULL,
                                         AddressLine1  TEXT NOT NULL,
                                         AddressLine2  TEXT,
                                         City  TEXT NOT NULL,
                                         State  TEXT NOT NULL,
                                         ZIP  TEXT NOT NULL,
                                         Photopath TEXT,
                                         Shortcode TEXT NOT NULL,
                                         CurrentTestStatus TEXT,
                                         Owner  TEXT);

                                     """;
        
        string createUnitsTableSQL = """
                                     CREATE TABLE IF NOT EXISTS Units (
                                         ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                         SiteID  TEXT NOT NULL,
                                         Modality  TEXT NOT NULL,
                                         Make  TEXT NOT NULL,
                                         Model  TEXT NOT NULL,
                                         SerialNumber  TEXT NOT NULL,
                                         ModelNumber  TEXT,
                                         LocalID  TEXT,
                                         Department TEXT,
                                         Photopath  TEXT,
                                         Room TEXT,
                                         LastTested DATETIME,
                                         CurrentStatus TEXT,
                                         Notes TEXT,
                                         Owner  TEXT);

                                     """;
        
        string createUsersTableSQL = """
                                     CREATE TABLE IF NOT EXISTS Users (
                                         ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                         FirstName  TEXT,
                                         LastName  TEXT,
                                         Username  TEXT NOT NULL,
                                         Password  TEXT NOT NULL,
                                         PasswordResetFlag INTEGER NOT NULL,
                                         AccessLevel INTEGER NOT NULL,
                                         Title  TEXT,
                                         Role  TEXT,
                                         Photopath  TEXT,
                                         AddressLine1 TEXT,
                                         AddressLine2  TEXT,
                                         City TEXT,
                                         State DATETIME,
                                         ZIP TEXT ,
                                         OfficeNumber TEXT,
                                         Email  TEXT,
                                         Phone  TEXT,
                                         LastLoggedIn DATETIME);

                                     """;
        string createDefaultAdminSQL = """
                                       INSERT INTO Users (ID, FirstName, LastName, Username, Password, PasswordResetFlag, AccessLevel) 
                                       SELECT  1,'System', 'Administrator Account', 'Admin', 'Admin', 1, 0
                                       WHERE NOT EXISTS(SELECT 1 FROM Users WHERE Username = 'Admin')
                                       """;
      
        using var connection = new SqliteConnection($"DataSource={GlobalConfig.currentDBPath}");
        connection.Open();
        
        using var siteCommand = connection.CreateCommand();
        siteCommand.CommandText = createSitesTableSQL;
        siteCommand.ExecuteNonQuery();
        
        using var unitCommand = connection.CreateCommand();
        unitCommand.CommandText = createUnitsTableSQL;
        unitCommand.ExecuteNonQuery();
        
        using var userCommand = connection.CreateCommand();
        userCommand.CommandText = createUsersTableSQL;
        userCommand.ExecuteNonQuery();
        
        using var adminUserCommand = connection.CreateCommand();
        adminUserCommand.CommandText = createDefaultAdminSQL;
        adminUserCommand.ExecuteNonQuery();
        
        connection.Close();
        
    }
    
}