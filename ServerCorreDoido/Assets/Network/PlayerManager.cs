
using UnityEngine;
using System.Collections.Generic;
using System.Net;

public class PlayerManager : MonoBehaviour
{
    [Header("Configurações")]
    [SerializeField] private int maxJogadores = 2;

    private List<PlayerData> jogadores = new List<PlayerData>();

    public int QuantidadeJogadores
    {
        get { return jogadores.Count; }
    }

    public int MaxJogadores
    {
        get { return maxJogadores; }
    }

    public bool ServidorCheio
    {
        get { return jogadores.Count >= maxJogadores; }
    }

    public PlayerData BuscarJogador(IPEndPoint endereco)
    {
        foreach (PlayerData jogador in jogadores)
        {
            if (jogador.endereco.Equals(endereco))
            {
                return jogador;
            }
        }

        return null;
    }

    public PlayerData AdicionarJogador(IPEndPoint endereco)
    {
        // Verifica se o jogador já está registrado.
        PlayerData existente = BuscarJogador(endereco);

        if (existente != null)
            return existente;

        // Verifica se o servidor está cheio.
        if (ServidorCheio)
            return null;

        // Procura o primeiro ID disponível.
        int novoID = 1;

        while (true)
        {
            bool IDEmUso = false;

            foreach (PlayerData jogador in jogadores)
            {
                if (jogador.playerID == novoID)
                {
                    IDEmUso = true;
                    break;
                }
            }

            if (!IDEmUso)
                break;

            novoID++;
        }

        PlayerData novoJogador = new PlayerData(
            novoID,
            endereco
        );

        jogadores.Add(novoJogador);

        Debug.Log(
            "Jogador registrado! ID: " + novoID +
            " | Endereço: " + endereco
        );

        return novoJogador;
    }

    public PlayerData BuscarPorID(int id)
    {
        foreach (PlayerData jogador in jogadores)
        {
            if (jogador.playerID == id)
                return jogador;
        }

        return null;
    }

    public void RemoverJogador(int id)
    {
        PlayerData jogador = BuscarPorID(id);

        if (jogador != null)
        {
            jogadores.Remove(jogador);

            Debug.Log("Jogador " + id + " removido.");
        }
    }

    public void RemoverJogador(IPEndPoint endereco)
    {
        PlayerData jogador = BuscarJogador(endereco);

        if (jogador == null)
            return;

        RemoverJogador(jogador.playerID);
    }
}
