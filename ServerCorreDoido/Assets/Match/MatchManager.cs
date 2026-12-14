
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
    [Header("Configurações")]
    [SerializeField] private float tempoContagem = 3f;

    private PlayerManager playerManager;
    private UDPServer udpServer;

    private MatchState estadoAtual = MatchState.WAITING_PLAYERS;

    private HashSet<int> jogadoresProntos = new HashSet<int>();

    public MatchState EstadoAtual
    {
        get { return estadoAtual; }
    }

    private void Awake()
    {
        playerManager = GetComponent<PlayerManager>();
        udpServer = GetComponent<UDPServer>();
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
            StartCoroutine(ContagemRegressiva());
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
    }
}
