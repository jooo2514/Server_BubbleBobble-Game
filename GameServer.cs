// =========================
// File: GameServer.cs
// =========================
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BubbleBobbleServer
{

    internal class ClientSession
    {
        public int Id;                        // 세션 고유 ID
        public TcpClient Tcp;
        public StreamReader Reader;
        public StreamWriter Writer;
        public CancellationTokenSource Cts = new CancellationTokenSource();

        public int PlayerId;                  // DB players.id
        public string Nickname = string.Empty;
    }

    internal class GameServer
    {
        private readonly int _port;
        private TcpListener _listener;
        private CancellationTokenSource _cts;

        // 접속 중 세션 관리 (세션ID -> 세션)
        private readonly Dictionary<int, ClientSession> _clients = new Dictionary<int, ClientSession>();
        private int _nextId = 1;

        public GameServer(int port) => _port = port;


        /// 서버 리스닝 시작
        public void Start()
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Any, _port);
            _listener.Start();

            // 비동기 Accept 루프
            Task.Run(() => AcceptLoop(_cts.Token));
            Console.WriteLine($"Listening on {_port}");
        }


        /// 서버 정지 및 모든 세션 종료
        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }

            lock (_clients)
            {
                foreach (var c in _clients.Values)
                {
                    try { c.Cts.Cancel(); } catch { }
                    try { c.Tcp.Close(); } catch { }
                }
                _clients.Clear();
            }
        }

        /// 신규 연결 수락 루프
        private async Task AcceptLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient tcp = null;
                try { tcp = await _listener.AcceptTcpClientAsync(); }
                catch (ObjectDisposedException) { break; }   // Stop() 호출된 경우
                catch { continue; }

                _ = Task.Run(() => HandleClient(tcp, ct));   // 개별 클라이언트 처리
            }
        }

  
        /// 개별 클라이언트 핸들링 (수신 루프)
        private async Task HandleClient(TcpClient tcp, CancellationToken serverCt)
        {
            tcp.NoDelay = true; // Nagle 끄기: 즉시 전송

            var ns = tcp.GetStream();
            var reader = new StreamReader(ns, Encoding.UTF8);
            var writer = new StreamWriter(ns, new UTF8Encoding(false)) { AutoFlush = true };

            var s = new ClientSession
            {
                Id = Interlocked.Increment(ref _nextId),
                Tcp = tcp,
                Reader = reader,
                Writer = writer
            };
            lock (_clients) _clients[s.Id] = s;

            await SendAsync(s, new { type = "welcome", id = s.Id, version = "1.0" });

            var ct = CancellationTokenSource.CreateLinkedTokenSource(serverCt, s.Cts.Token).Token;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(); // JSON 1줄
                    if (line == null) break;                 // 연결 종료

                    dynamic msg = null;
                    try { msg = JsonConvert.DeserializeObject(line); }
                    catch { continue; } // 파싱 실패 시 무시

                    HandleMessage(s, msg);
                }
            }
            catch { /* 네트워크 오류 등 */ }
            finally
            {
                lock (_clients) _clients.Remove(s.Id);
                try { tcp.Close(); } catch { }
                Console.WriteLine($"Client {s.Id} disconnected");
            }
        }


        /// 클라이언트에서 들어온 메시지
        private void HandleMessage(ClientSession s, dynamic msg)
        {
            if (msg == null || msg.type == null) return;
            string type = (string)msg.type;

            switch (type)
            {
                case "register":
                    {
                        string nickname = msg.nickname != null ? (string)msg.nickname : "Player";
                        int pid = Db.EnsurePlayer(nickname);
                        s.PlayerId = pid;
                        s.Nickname = nickname;
                        SendAsync(s, new { type = "registered", playerId = pid, nickname }).Wait();
                        break;
                    }

                case "start_game":
                    {
                        if (s.PlayerId == 0)
                        {
                            SendAsync(s, new { type = "error", message = "Not registered" }).Wait();
                            return;
                        }
                        // 실제 서버 권위 게임 루프는 생략하고 시작 신호만 보냄
                        SendAsync(s, new { type = "game_started" }).Wait();
                        break;
                    }

                case "submit_score":
                    {
                        if (s.PlayerId == 0) return;

                        int score = msg.score != null ? (int)msg.score : 0;
                        int seconds = msg.seconds != null ? (int)msg.seconds : 0;

                        try
                        {
                            Db.InsertRun(s.PlayerId, s.Nickname, score, seconds);
                            SendAsync(s, new { type = "ack", name = "submit_score" }).Wait();
                        }
                        catch (Exception ex)
                        {
                            // DB 실패는 error로 에코
                            SendAsync(s, new { type = "error", message = ex.Message }).Wait();
                        }
                        break;
                    }

                case "get_ranking":
                    {
                        int topN = msg.top != null ? (int)msg.top : 20;

                        var dt = Db.GetRanking(topN);
                        var list = dt.AsEnumerable().Select(r => new
                        {
                            nickname = r.Field<string>("nickname"),
                            score = Convert.ToInt32(r["score"]),
                            seconds = Convert.ToInt32(r["seconds"]),
                            created_at = Convert.ToDateTime(r["created_at"]).ToString("yyyy-MM-dd HH:mm:ss")
                        }).ToArray();

                        SendAsync(s, new { type = "ranking", items = list }).Wait();
                        break;
                    }
            }
        }

        /// JSON 직렬화 후 1줄로 전송
        private Task SendAsync(ClientSession s, object obj)
        {
            try
            {
                return s.Writer.WriteAsync(JsonConvert.SerializeObject(obj) + "\n");
            }
            catch
            {
                return Task.CompletedTask; // 끊긴 연결 등
            }
        }
    }
}
