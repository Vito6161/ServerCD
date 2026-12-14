
using UnityEngine;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Globalization;

public class UDPServer : MonoBehaviour
{
    [Header("Configurações")]
    [SerializeField] private int porta = 9050;

    private UdpClient servidor;
    private Thread threadRecepcao;
    private volatile bool servidorAtivo;

    private MatchManager matchManager;

    // Filas para transferir informações da thread de rede
    // para a thread principal do Unity.
    private ConcurrentQueue<DatagramaRecebido> filaMensagens =
        new ConcurrentQueue<DatagramaRecebido>();

    private ConcurrentQueue<string> filaLogs =
        new ConcurrentQueue<string>();

    // Jogadores identificados pelo IP e pela porta de origem.
    private PlayerManager playerManager;

    private List<string> ipsLocais = new List<string>();

    private string statusServidor = "Servidor desligado";

    private class DatagramaRecebido
    {
        public byte[] dados;
        public IPEndPoint remetente;

        public DatagramaRecebido(byte[] dados, IPEndPoint remetente)
        {
            this.dados = dados;
            this.remetente = remetente;
        }
    }

    private void Start()
    {
        playerManager = GetComponent<PlayerManager>();
        matchManager = GetComponent<MatchManager>();

        if (playerManager == null || matchManager == null)
        {
            Debug.LogError(
                "PlayerManager ou MatchManager não encontrado!"
            );
            return;
        }

        IniciarServidor();
    }

    public void IniciarServidor()
    {
        if (servidorAtivo)
            return;

        try
        {
            // Abre a porta UDP em todas as interfaces de rede.
            servidor = new UdpClient(
                new IPEndPoint(IPAddress.Any, porta)
            );

            servidorAtivo = true;

            AtualizarIPsLocais();

            // A recepção acontece em uma thread separada.
            threadRecepcao = new Thread(ReceberMensagens);
            threadRecepcao.IsBackground = true;
            threadRecepcao.Start();

            statusServidor = "Servidor ativo";

            Debug.Log("Servidor UDP iniciado na porta " + porta);
        }
        catch (Exception e)
        {
            statusServidor = "Erro ao iniciar servidor";
            Debug.LogError("Erro ao iniciar servidor: " + e.Message);
        }
    }

    private void ReceberMensagens()
    {
        while (servidorAtivo)
        {
            try
            {
                IPEndPoint remetente = new IPEndPoint(
                    IPAddress.Any, 0
                );

                // Aguarda um pacote UDP.
                byte[] dados = servidor.Receive(ref remetente);

                // Não acessamos componentes do Unity nesta thread.
                filaMensagens.Enqueue(
                    new DatagramaRecebido(dados, remetente)
                );
            }
            catch (ObjectDisposedException)
            {
                // Acontece quando o servidor é fechado.
                break;
            }
            catch (SocketException e)
            {
                if (servidorAtivo)
                    filaLogs.Enqueue("Erro de rede: " + e.Message);

                break;
            }
            catch (Exception e)
            {
                if (servidorAtivo)
                    filaLogs.Enqueue("Erro: " + e.Message);

                break;
            }
        }
    }

    private void Update()
    {
        // Processa os pacotes na thread principal do Unity.
        while (filaMensagens.TryDequeue(out DatagramaRecebido pacote))
        {
            ProcessarMensagem(pacote);
        }

        while (filaLogs.TryDequeue(out string mensagem))
        {
            Debug.LogError(mensagem);
        }
    }

   
    private void ProcessarMensagem(DatagramaRecebido pacote)
    {
        string mensagem = Encoding.UTF8.GetString(pacote.dados).Trim();

        string[] partes = mensagem.Split('|');

        if (partes[0] == "CONNECT_REQUEST")
        {
            ReceberPedidoConexao(pacote.remetente);
        }
        else if (partes[0] == "PLAYER_READY")
        {
            PlayerData jogador = playerManager.BuscarJogador(
                pacote.remetente
            );

            if (jogador != null)
            {
                matchManager.JogadorPronto(jogador.playerID);
            }
        }
        else if (partes[0] == "PLAYER_POSITION")
        {
            ProcessarPosicao(pacote.remetente, partes);
        }
    }

    private void ProcessarPosicao(IPEndPoint remetente, string[] partes)
    {
        // Só aceita posições durante a corrida.
        if (matchManager.EstadoAtual != MatchState.RACING)
            return;

        // Identifica o jogador pelo endereço de origem.
        PlayerData jogador = playerManager.BuscarJogador(remetente);

        if (jogador == null)
            return;

        // Formato esperado:
        // PLAYER_POSITION|sequencia|x|y|rotacao

        if (partes.Length != 5)
            return;

        if (!int.TryParse(partes[1], out int sequencia))
            return;

        if (!float.TryParse(partes[2], NumberStyles.Float,
            CultureInfo.InvariantCulture, out float x))
            return;

        if (!float.TryParse(partes[3], NumberStyles.Float,
            CultureInfo.InvariantCulture, out float y))
            return;

        if (!float.TryParse(partes[4], NumberStyles.Float,
            CultureInfo.InvariantCulture, out float rotacao))
            return;

        if (float.IsNaN(x) || float.IsInfinity(x) ||
            float.IsNaN(y) || float.IsInfinity(y) ||
            float.IsNaN(rotacao) || float.IsInfinity(rotacao))
            return;

        // O servidor adiciona o ID verdadeiro do remetente.
        string resposta =
            "PLAYER_POSITION|" +
            jogador.playerID + "|" +
            sequencia + "|" +
            x.ToString(CultureInfo.InvariantCulture) + "|" +
            y.ToString(CultureInfo.InvariantCulture) + "|" +
            rotacao.ToString(CultureInfo.InvariantCulture);

        EnviarParaAdversario(jogador.playerID, resposta);
    }

    public void EnviarParaAdversario(int playerID, string mensagem)
    {
        for (int id = 1; id <= playerManager.MaxJogadores; id++)
        {
            if (id == playerID)
                continue;

            PlayerData jogador = playerManager.BuscarPorID(id);

            if (jogador != null)
            {
                EnviarResposta(mensagem, jogador.endereco);
            }
        }
    }


    private void ReceberPedidoConexao(IPEndPoint jogador)
    {
        PlayerData existente = playerManager.BuscarJogador(jogador);

        if (existente != null)
        {
            EnviarResposta(
                "CONNECTION_ACCEPTED|" + existente.playerID,
                jogador
            );

            if (matchManager.EstadoAtual == MatchState.WAITING_PLAYERS)
                EnviarResposta("WAITING_PLAYER", jogador);
            else if (matchManager.EstadoAtual == MatchState.PREPARING)
                EnviarResposta("PREPARING", jogador);

            return;
        }

        if (playerManager.ServidorCheio)
        {
            EnviarResposta("SERVER_FULL", jogador);
            return;
        }

        PlayerData novoJogador = playerManager.AdicionarJogador(jogador);

        if (novoJogador == null)
            return;

        EnviarResposta(
            "CONNECTION_ACCEPTED|" + novoJogador.playerID,
            jogador
        );

        if (playerManager.QuantidadeJogadores < playerManager.MaxJogadores)
        {
            EnviarResposta("WAITING_PLAYER", jogador);
        }
        else
        {
            matchManager.IniciarPreparacao();
        }
    }

    private void EnviarResposta(string mensagem, IPEndPoint destino)
    {
        try
        {
            byte[] dados = Encoding.UTF8.GetBytes(mensagem);

            servidor.Send(dados, dados.Length, destino);
        }
        catch (Exception e)
        {
            Debug.LogError("Erro ao enviar resposta: " + e.Message);
        }
    }

    private void AtualizarIPsLocais()
    {
        ipsLocais.Clear();

        try
        {
            IPAddress[] enderecos = Dns.GetHostEntry(
                Dns.GetHostName()
            ).AddressList;

            foreach (IPAddress endereco in enderecos)
            {
                if (endereco.AddressFamily == AddressFamily.InterNetwork
                    && !IPAddress.IsLoopback(endereco))
                {
                    ipsLocais.Add(endereco.ToString());
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Não foi possível obter os IPs: " + e.Message);
        }
    }

    public void EnviarParaTodos(string mensagem)
    {
        for (int id = 1; id <= playerManager.MaxJogadores; id++)
        {
            PlayerData jogador = playerManager.BuscarPorID(id);

            if (jogador != null)
            {
                EnviarResposta(mensagem, jogador.endereco);
            }
        }
    }

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(10, 10, 350, 300));

        GUILayout.Label("=== SERVIDOR UDP ===");
        GUILayout.Label("Status: " + statusServidor);
        GUILayout.Label("Porta: " + porta);

        GUILayout.Space(10);
        GUILayout.Label("Endereços IPv4:");

        foreach (string ip in ipsLocais)
        {
            GUILayout.Label(ip);
        }

        GUILayout.Space(10);
        GUILayout.Label(
            "Jogadores: " + playerManager.QuantidadeJogadores +
            " / " + playerManager.MaxJogadores
        );

        GUILayout.EndArea();
    }

    private void OnDestroy()
    {
        PararServidor();
    }

    private void OnApplicationQuit()
    {
        PararServidor();
    }

    public void PararServidor()
    {
        if (!servidorAtivo)
            return;

        servidorAtivo = false;

        if (servidor != null)
        {
            servidor.Close();
            servidor = null;
        }

        if (threadRecepcao != null && threadRecepcao.IsAlive)
        {
            threadRecepcao.Join(500);
            threadRecepcao = null;
        }

        statusServidor = "Servidor desligado";

        Debug.Log("Servidor UDP encerrado.");
    }
}
