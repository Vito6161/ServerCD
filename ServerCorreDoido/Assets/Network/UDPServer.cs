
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

    // ID do poder -> ID do jogador que coletou.
    private Dictionary<int, int> poderesColetados =
        new Dictionary<int, int>();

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
            poderesColetados.Clear();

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
        else if (partes[0] == "POWER_PICKUP")
        {
            ProcessarColetaPoder(pacote.remetente, partes);
        }
        else if (partes[0] == "FINISH_REQUEST")
        {
            PlayerData jogador = playerManager.BuscarJogador(pacote.remetente);

            if (jogador != null)
            {
                matchManager.JogadorChegou(jogador.playerID);
            }
        }
        else if (partes[0] == "LEAVE_MATCH")
        {
            ProcessarSaida(pacote.remetente);
        }
    }

    private void ProcessarSaida(IPEndPoint remetente)
    {
        PlayerData jogador = playerManager.BuscarJogador(remetente);

        if (jogador == null)
            return;

        Debug.Log("Jogador " + jogador.playerID + " saiu da partida.");

        playerManager.RemoverJogador(jogador.playerID);

        // Só reinicia quando os dois jogadores saírem.
        if (playerManager.QuantidadeJogadores == 0)
        {
            poderesColetados.Clear();

            matchManager.ReiniciarPartida();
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

        // Atualiza a posição do jogador no MatchManager.
        matchManager.AtualizarPosicaoJogador(
            jogador.playerID,
            new Vector2(x, y)
        );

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

        // Impede novas conexões enquanto a partida anterior não foi encerrada.
        if (matchManager.EstadoAtual != MatchState.WAITING_PLAYERS)
        {
            EnviarResposta("MATCH_CLOSING", jogador);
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


    
    private void ProcessarColetaPoder(
        IPEndPoint remetente, string[] partes)
    {
        if (matchManager.EstadoAtual != MatchState.RACING)
            return;

        if (partes.Length != 2)
            return;

        if (!int.TryParse(partes[1], out int idPoder))
            return;

        if (idPoder <= 0)
            return;

        PlayerData jogador = playerManager.BuscarJogador(remetente);

        if (jogador == null)
            return;

        // Verifica se o poder já foi coletado.
        if (poderesColetados.TryGetValue(idPoder, out int dono))
        {
            if (dono == jogador.playerID)
            {
                // O mesmo jogador está reenviando a solicitação.
                // Reenvia a confirmação para ele.
                EnviarResposta(
                    "POWER_PICKUP_ACCEPTED|" + idPoder,
                    jogador.endereco
                );

                // Reenvia o aviso ao adversário também.
                EnviarParaAdversario(
                    jogador.playerID,
                    "POWER_PICKUP|" + idPoder
                );
            }
            else
            {
                // Outro jogador já coletou esse poder.
                EnviarResposta(
                    "POWER_PICKUP_REJECTED|" + idPoder,
                    jogador.endereco
                );
            }

            return;
        }

        // O primeiro jogador a solicitar fica com o poder.
        poderesColetados.Add(idPoder, jogador.playerID);

        Debug.Log(
            "Jogador " + jogador.playerID +
            " coletou o poder " + idPoder
        );

        // Confirma ao jogador que coletou.
        EnviarResposta(
            "POWER_PICKUP_ACCEPTED|" + idPoder,
            jogador.endereco
        );

        // Avisa ao adversário para destruir o objeto.
        EnviarParaAdversario(
            jogador.playerID,
            "POWER_PICKUP|" + idPoder
        );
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
