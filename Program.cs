using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace MyAI;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new ChatForm());
    }
}

public class ChatForm : Form
{
    readonly RichTextBox chat = new();
    readonly TextBox input = new();
    readonly Button send = new() { Text = "Отправить", Width = 110 };
    readonly Button keyButton = new() { Text = "API-ключ", Width = 100 };
    readonly Button newButton = new() { Text = "Новый чат", Width = 100 };
    readonly Label status = new() { Text = "Готов к работе", AutoSize = true };
    readonly List<object> history = new();
    readonly HttpClient http = new();

    string KeyFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyAI", "key.dat");

    public ChatForm()
    {
        Text = "MyAI — личный ИИ-чат";
        Width = 900; Height = 680;
        MinimumSize = new Size(650, 450);
        BackColor = Color.FromArgb(25, 27, 33);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8), BackColor = BackColor };
        var title = new Label { Text = "MyAI", Font = new Font("Segoe UI", 17, FontStyle.Bold), AutoSize = true, Padding = new Padding(4, 0, 20, 0) };
        top.Controls.Add(title); top.Controls.Add(keyButton); top.Controls.Add(newButton);

        chat.Dock = DockStyle.Fill;
        chat.ReadOnly = true;
        chat.BackColor = Color.FromArgb(34, 37, 45);
        chat.ForeColor = Color.White;
        chat.BorderStyle = BorderStyle.None;
        chat.Font = new Font("Segoe UI", 11);
        chat.Padding = new Padding(12);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 88, Padding = new Padding(10), BackColor = BackColor };
        input.Multiline = true; input.AcceptsReturn = true; input.Dock = DockStyle.Fill;
        input.BackColor = Color.FromArgb(44, 47, 56); input.ForeColor = Color.White;
        input.BorderStyle = BorderStyle.FixedSingle; input.Font = new Font("Segoe UI", 11);
        send.Dock = DockStyle.Right; send.BackColor = Color.FromArgb(54, 95, 205); send.ForeColor = Color.White; send.FlatStyle = FlatStyle.Flat;
        bottom.Controls.Add(input); bottom.Controls.Add(send);

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 26, Padding = new Padding(10, 3, 10, 2) };
        statusPanel.Controls.Add(status);

        Controls.Add(chat); Controls.Add(bottom); Controls.Add(statusPanel); Controls.Add(top);

        send.Click += async (_, _) => await SendMessage();
        input.KeyDown += async (_, e) => {
            if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; await SendMessage(); }
        };
        keyButton.Click += (_, _) => SetKey();
        newButton.Click += (_, _) => { history.Clear(); chat.Clear(); status.Text = "Начат новый чат"; };
        if (string.IsNullOrWhiteSpace(ReadKey()))
            Shown += (_, _) => SetKey();
    }

    string? ReadKey()
    {
        try {
            if (!File.Exists(KeyFile)) return null;
            var protectedBytes = File.ReadAllBytes(KeyFile);
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser));
        } catch { return null; }
    }

    void SetKey()
    {
        using var dialog = new Form { Text = "Настройка OpenAI API", Width = 500, Height = 160, StartPosition = FormStartPosition.CenterParent, BackColor = BackColor, ForeColor = ForeColor };
        var box = new TextBox { Left = 12, Top = 15, Width = 455, UseSystemPasswordChar = true, Text = ReadKey() ?? "" };
        var save = new Button { Text = "Сохранить", Left = 365, Top = 55, Width = 100, DialogResult = DialogResult.OK };
        dialog.Controls.Add(new Label { Text = "Вставь API-ключ OpenAI:", Left = 12, Top = 0, AutoSize = true });
        dialog.Controls.Add(box); dialog.Controls.Add(save); dialog.AcceptButton = save;
        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(box.Text))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)!);
            var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(box.Text.Trim()), null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(KeyFile, encrypted);
            status.Text = "API-ключ сохранён на этом компьютере";
        }
    }

    void AddLine(string who, string text)
    {
        chat.SelectionStart = chat.TextLength;
        chat.SelectionColor = Color.FromArgb(130, 170, 255);
        chat.AppendText(who + "\r\n");
        chat.SelectionColor = Color.White;
        chat.AppendText(text + "\r\n\r\n");
        chat.ScrollToCaret();
    }

    async Task SendMessage()
    {
        var message = input.Text.Trim();
        if (message.Length == 0 || !send.Enabled) return;
        var key = ReadKey();
        if (string.IsNullOrWhiteSpace(key)) { SetKey(); key = ReadKey(); if (string.IsNullOrWhiteSpace(key)) return; }

        input.Clear();
        AddLine("Ты", message);
        history.Add(new { role = "user", content = message });
        send.Enabled = false; status.Text = "Думаю…";
        try
        {
            var payload = new {
                model = "gpt-6.3-astra",
                instructions = "Ты дружелюбный и полезный ИИ-помощник. Отвечай на языке пользователя.",
                input = history
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await http.SendAsync(req);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new Exception($"HTTP {(int)response.StatusCode}: {body}");

            using var doc = JsonDocument.Parse(body);
            var output = new StringBuilder();
            foreach (var item in doc.RootElement.GetProperty("output").EnumerateArray())
                if (item.TryGetProperty("content", out var contents))
                    foreach (var part in contents.EnumerateArray())
                        if (part.TryGetProperty("text", out var textNode)) output.AppendLine(textNode.GetString());

            var answer = output.ToString().Trim();
            if (answer.Length == 0) answer = "(Пустой ответ)";
            history.Add(new { role = "assistant", content = answer });
            AddLine("MyAI", answer);
            status.Text = "Готов к работе";
        }
        catch (Exception ex)
        {
            if (history.Count > 0) history.RemoveAt(history.Count - 1);
            AddLine("Ошибка", ex.Message);
            status.Text = "Не удалось получить ответ";
        }
        finally { send.Enabled = true; input.Focus(); }
    }
}
