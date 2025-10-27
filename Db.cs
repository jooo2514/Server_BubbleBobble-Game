// =========================
// File: Db.cs
// =========================
using MySql.Data.MySqlClient;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BubbleBobbleServer
{

    /// MySQL 접근 유틸리티
    internal static class Db
    {
        private static string ConnStr => ConfigurationManager.AppSettings["MySqlConn"];

        /// <summary>
        /// 닉네임으로 플레이어가 존재하면 id 반환, 없으면 새로 만들고 id 반환
        /// </summary>
        public static int EnsurePlayer(string nickname)
        {
            using (var conn = new MySqlConnection(ConnStr))
            {
                conn.Open();

                // 1) 이미 있는지 확인
                using (var cmd = new MySqlCommand("SELECT id FROM players WHERE nickname=@nn LIMIT 1", conn))
                {
                    cmd.Parameters.AddWithValue("@nn", nickname);
                    var r = cmd.ExecuteScalar();
                    if (r != null && r != DBNull.Value)
                        return Convert.ToInt32(r);
                }

                // 2) 없으면 INSERT 후 LAST_INSERT_ID 반환
                using (var cmd = new MySqlCommand(
                    "INSERT INTO players(nickname) VALUES(@nn); SELECT LAST_INSERT_ID();", conn))
                {
                    cmd.Parameters.AddWithValue("@nn", nickname);
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
        }


        /// 한 번의 게임 기록 저장
        public static void InsertRun(int playerId, string nickname, int score, int seconds)
        {
            using (var conn = new MySqlConnection(ConnStr))
            {
                conn.Open();

                // 이미 있는 플레이어면 UPDATE로 갱신
                using (var cmd = new MySqlCommand(
                    "UPDATE players SET score=@sc, seconds=@sec, created_at=NOW() WHERE id=@pid", conn))
                {
                    cmd.Parameters.AddWithValue("@pid", playerId);
                    cmd.Parameters.AddWithValue("@sc", score);
                    cmd.Parameters.AddWithValue("@sec", seconds);
                    cmd.ExecuteNonQuery();
                }
            }
        }



        //점수 내림차순 / 시간 오름차순으로 상위 N개 랭킹 조회

        public static DataTable GetRanking(int topN)
        {
            using (var conn = new MySqlConnection(ConnStr))
            {
                conn.Open();

                using (var cmd = new MySqlCommand(
                    "SELECT nickname, score, seconds, created_at FROM players ORDER BY score DESC, seconds ASC LIMIT @n",
                    conn))
                {
                    cmd.Parameters.AddWithValue("@n", topN);

                    using (var da = new MySqlDataAdapter(cmd))
                    {
                        var dt = new DataTable();
                        da.Fill(dt);
                        return dt;
                    }
                }
            }
        }
    }
}
