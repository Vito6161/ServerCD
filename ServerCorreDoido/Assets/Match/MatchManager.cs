
using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public enum MatchState
{
    WAITING_PLAYERS,
    PREPARING,
    STARTING,
    RACING,
    FINISHED,
    REMATCH,
    CANCELLED
}

public class MatchManager : MonoBehaviour
{
    [Header("Eliminação")]
    [SerializeField] private float maxDistance = 30f;

    private Vector2[] posicoesJogadores = new Vector2[2];
    private bool[] recebeuPosicao = new bool[2];

    private int jogadorEliminado = 0;

    [Header("Configurações")]
    [SerializeField] private float tempoContagem = 3f;

    private PlayerManager playerManager;
    private UDPServer udpServer;

    private int IDVencedor = 0;

    private MatchState estadoAtual = MatchState.WAITING_PLAYERS;

    private HashSet<int> jogadoresProntos = new HashSet<int>();

    private Coroutine contagemCoroutine;

    public MatchState EstadoAtual
    {
        get { return estadoAtual; }
    }

    private void Awake()
    {
        playerManager = GetComponent<PlayerManager>();
        udpServer = GetComponent<UDPServer>();
    }


    public void AtualizarPosicaoJogador(int playerID, Vector2 posicao)
    {
        if (estadoAtual != MatchState.RACING)
            return;

        if (playerID < 1 || playerID > 2)
            return;

        posicoesJogadores[playerID - 1] = posicao;
        recebeuPosicao[playerID - 1] = true;

        VerificarDistancia();
    }

    private void VerificarDistancia()
    {
        if (estadoAtual != MatchState.RACING)
            return;

        if (!recebeuPosicao[0] || !recebeuPosicao[1])
            return;

        float distancia = Vector2.Distance(
            posicoesJogadores[0],
            posicoesJogadores[1]
        );

        if (distancia <= maxDistance)
            return;

        int jogadorMaisAEsquerda =
            posicoesJogadores[0].x < posicoesJogadores[1].x ? 1 : 2;

        EliminarJogador(jogadorMaisAEsquerda);
    }

    private void EliminarJogador(int playerID)
    {
        if (estadoAtual != MatchState.RACING)
            return;

        jogadorEliminado = playerID;
        estadoAtual = MatchState.FINISHED;

        Debug.Log("Jogador " + playerID + " foi eliminado!");

        udpServer.EnviarParaTodos(
            "PLAYER_ELIMINATED|" + jogadorEliminado
        );
    }


    public void IniciarPreparacao()
    {
        if (estadoAtual != MatchState.WAITING_PLAYERS)
            return;

        if (playerManager.QuantidadeJogadores < playerManager.MaxJogadores)
            return;

        estadoAtual = MatchState.PREPARING;

        jogadoresProntos.Clear();

        Debug.Log("Partida em preparação!");

        udpServer.EnviarParaTodos("PREPARING");
    }

    public void JogadorPronto(int playerID)
    {
        if (estadoAtual != MatchState.PREPARING)
            return;

        // Confirma se o ID pertence a um jogador conectado.
        if (playerManager.BuscarPorID(playerID) == null)
            return;

        // HashSet impede que o mesmo jogador seja contado duas vezes.
        jogadoresProntos.Add(playerID);

        Debug.Log(
            "Jogador " + playerID + " está pronto! " +
            jogadoresProntos.Count + "/" + playerManager.MaxJogadores
        );

        udpServer.EnviarParaTodos("PLAYER_READY|" + playerID);

        if (jogadoresProntos.Count >= playerManager.MaxJogadores)
        {
            contagemCoroutine = StartCoroutine(ContagemRegressiva());
        }
    }

    private IEnumerator ContagemRegressiva()
    {
        estadoAtual = MatchState.STARTING;

        int segundos = Mathf.CeilToInt(tempoContagem);

        while (segundos > 0)
        {
            udpServer.EnviarParaTodos(
                "START_COUNTDOWN|" + segundos
            );

            Debug.Log("Corrida começando em: " + segundos);

            yield return new WaitForSeconds(1f);

            segundos--;
        }

        estadoAtual = MatchState.RACING;

        udpServer.EnviarParaTodos("GAME_START");

        Debug.Log("CORRIDA INICIADA!");

        contagemCoroutine = null;
    }

    
    public void JogadorChegou(int playerID)
    {
        if (playerManager.BuscarPorID(playerID) == null)
            return;

        // A corrida já terminou: reenvia o resultado.
        if (estadoAtual == MatchState.FINISHED)
        {
            udpServer.EnviarParaTodos(
                "RACE_FINISHED|" + IDVencedor
            );

            return;
        }

        if (estadoAtual != MatchState.RACING)
            return;

        IDVencedor = playerID;
        estadoAtual = MatchState.FINISHED;

        Debug.Log("Jogador vencedor: " + IDVencedor);

        udpServer.EnviarParaTodos(
            "RACE_FINISHED|" + IDVencedor
        );
    }

    public void ReiniciarPartida()
    {
        if (contagemCoroutine != null)
        {
            StopCoroutine(contagemCoroutine);
            contagemCoroutine = null;
        }

        estadoAtual = MatchState.WAITING_PLAYERS;

        jogadoresProntos.Clear();

        IDVencedor = 0;
        jogadorEliminado = 0;

        for (int i = 0; i < 2; i++)
        {
            posicoesJogadores[i] = Vector2.zero;
            recebeuPosicao[i] = false;
        }

        Debug.Log("Partida reiniciada. Aguardando jogadores.");
    }

}
