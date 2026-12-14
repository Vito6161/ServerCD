using System.Net;

[System.Serializable]
public class PlayerData
{
    public int playerID;
    public IPEndPoint endereco;

    public PlayerData(int id, IPEndPoint endpoint)
    {
        playerID = id;
        endereco = endpoint;
    }
}
