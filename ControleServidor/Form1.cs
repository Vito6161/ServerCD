using System.Diagnostics;
using System.IO;
using System;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ControleServidor
{
    public partial class Form1 : Form
    {
        private Process processoServidor;
        private Label lblStatus;
        private Label lblIP;
        private Label lblJogadores;

        private Button btnIniciar;
        private Button btnEncerrar;

        private UdpClient receptorControle;
        private Thread threadRecepcao;
        private volatile bool recebendoStatus;

        public Form1()
        {
            InitializeComponent();

            Text = "Controle do Servidor";
            Width = 500;
            Height = 350;
            StartPosition = FormStartPosition.CenterScreen;

            MontarInterface();
            IniciarRecepcaoStatus();

            btnIniciar.Click += (sender, e) => IniciarServidor();
            btnEncerrar.Click += (sender, e) => EncerrarServidor();
            FormClosing += (sender, e) => EncerrarRecepcaoStatus();
        }

        
        private void MontarInterface()
        {
            lblStatus = CriarLabel("Status: Desligado", 30, 30);
            lblIP = CriarLabel("IP: --", 30, 100);
            lblJogadores = CriarLabel("Jogadores: 0 / 2", 30, 160);

            btnIniciar = new Button();
            btnIniciar.Text = "Ligar servidor";
            btnIniciar.Location = new Point(30, 230);
            btnIniciar.Size = new Size(180, 40);

            btnEncerrar = new Button();
            btnEncerrar.Text = "Desligar servidor";
            btnEncerrar.Location = new Point(240, 230);
            btnEncerrar.Size = new Size(180, 40);
            btnEncerrar.Enabled = false;

            Controls.Add(lblStatus);
            Controls.Add(lblIP);
            Controls.Add(lblJogadores);
            Controls.Add(btnIniciar);
            Controls.Add(btnEncerrar);
        }


        private Label CriarLabel(string texto, int x, int y)
        {
            return new Label()
            {
                Text = texto,
                Location = new Point(x, y),
                AutoSize = true,
                Font = new Font("Arial", 12)
            };
        }


        private void IniciarServidor()
        {
            try
            {
                string caminhoServidor = Path.GetFullPath(
                    Path.Combine(
                        AppContext.BaseDirectory,
                        @"..\Servidor\ServerCorreDoido.exe"
                    )
                );
                

                if (!File.Exists(caminhoServidor))
                {
                    MessageBox.Show(
                        "Executável não encontrado:\n" + caminhoServidor,
                        "Erro",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error
                    );

                    return;
                }

                processoServidor = new Process();

                processoServidor.StartInfo.FileName = caminhoServidor;
                processoServidor.StartInfo.WorkingDirectory =
                    Path.GetDirectoryName(caminhoServidor);

                processoServidor.StartInfo.UseShellExecute = false;
                processoServidor.StartInfo.CreateNoWindow = true;

                processoServidor.Start();
            }
            catch (Exception erro)
            {
                MessageBox.Show(
                    "Não foi possível iniciar o servidor:\n" + erro.Message,
                    "Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }


        private void EncerrarServidor()
        {
            try
            {
                if (processoServidor == null || processoServidor.HasExited)
                {
                    AtualizarInterfaceServidor(false);
                    return;
                }

                using (UdpClient remetente = new UdpClient())
                {
                    byte[] dados = Encoding.UTF8.GetBytes("STOP");

                    remetente.Send(
                        dados,
                        dados.Length,
                        "127.0.0.1",
                        9052
                    );
                }

                bool encerrou = processoServidor.WaitForExit(5000);

                if (encerrou)
                {
                    processoServidor.Dispose();
                    processoServidor = null;

                    AtualizarInterfaceServidor(false);
                }
                else
                {
                    MessageBox.Show(
                        "O servidor não respondeu ao comando de desligamento.",
                        "Aviso",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                }
            }
            catch (Exception erro)
            {
                MessageBox.Show(
                    "Erro ao encerrar o servidor:\n" + erro.Message,
                    "Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }


        private void AtualizarInterfaceServidor(bool ligado)
        {
            lblStatus.Text = ligado ? "Status: Ligado" : "Status: Desligado";

            btnIniciar.Enabled = !ligado;
            btnEncerrar.Enabled = ligado;
        }

        private void IniciarRecepcaoStatus()
        {
            try
            {
                receptorControle = new UdpClient(9051);
                recebendoStatus = true;

                threadRecepcao = new Thread(() =>
                {
                    IPEndPoint remetente = new IPEndPoint(IPAddress.Any, 0);

                    while (recebendoStatus)
                    {
                        try
                        {
                            byte[] dados = receptorControle.Receive(ref remetente);

                            string mensagem = Encoding.UTF8.GetString(dados);

                            BeginInvoke(new Action(() =>
                            {
                                ProcessarMensagem(mensagem);
                            }));
                        }
                        catch (SocketException)
                        {
                            break;
                        }
                        catch (ObjectDisposedException)
                        {
                            break;
                        }
                    }
                });

                threadRecepcao.IsBackground = true;
                threadRecepcao.Start();
            }
            catch (Exception erro)
            {
                MessageBox.Show(
                    "Erro ao iniciar comunicação com o servidor:\n" + erro.Message
                );
            }
        }


        
        private void ProcessarMensagem(string mensagem)
        {
            if (processoServidor == null || processoServidor.HasExited)
                return;

            string[] partes = mensagem.Split('|');

            if (partes.Length < 3) return;

            string status = partes[0];
            string ip = partes[1];
            string jogadores = partes[2];

            lblStatus.Text = $"Status: {status}";
            lblIP.Text = $"IP: {ip}";
            lblJogadores.Text = $"Jogadores: {jogadores} / 2";

            btnIniciar.Enabled = false;
            btnEncerrar.Enabled = true;
        }



        private void EncerrarRecepcaoStatus()
        {
            recebendoStatus = false;

            if (receptorControle != null)
            {
                receptorControle.Close();
                receptorControle = null;
            }

            if (threadRecepcao != null && threadRecepcao.IsAlive)
            {
                threadRecepcao.Join(500);
                threadRecepcao = null;
            }
        }



    }
}
