using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;

namespace Olympus_2.Data;

public static class GlobalConfig
{
    public static string appDataFolder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string appFolder = Path.Combine(appDataFolder, "Olympus", "Olympus2");
    public static string appState = "Design";
    
    public static User currentUser = new();
    
    public static string assetPath_Sites = Path.Combine(appFolder, "Assets","Sites");
    public static string assetPath_Units = Path.Combine(appFolder, "Assets","Units");
    public static string assetPath_Personnel = Path.Combine(appFolder, "Assets","Personnel");
    public static string dbLocation_prod = Path.Combine(appFolder, $"Olympus2.db");
    public static string dbLocation_test = Path.Combine(appFolder, $"Olympus2_Test.db");


    public static string currentDBPath => appState == "Prod" ? dbLocation_prod : dbLocation_test;

}