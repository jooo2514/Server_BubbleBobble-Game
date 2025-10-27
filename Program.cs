// =========================
// File: Program.cs
// =========================
using System;
using System.Configuration;


namespace BubbleBobbleServer
{
    internal class Program
    {
        private static void Main(string[] args)
        {
            int port = int.Parse(ConfigurationManager.AppSettings["Port"] ?? "7777");


            var server = new GameServer(port);
            server.Start();


            Console.WriteLine($"Server running on {port}. Press ENTER to stop.");
            Console.ReadLine();


            server.Stop();
            Console.WriteLine("Server stopped.");
        }
    }
}