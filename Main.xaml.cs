using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;


namespace AI_APP_Platform
{
    /// <summary>
    /// Interaction logic for Main.xaml
    /// </summary>
    public partial class Main : Window
    {
        private readonly string connString =
            "Server=VIJAYENDRA\\SQLSERVER;Database=Tutorial;User Id=SuperAdmin;Password=superadmin123#;";
        private readonly HttpClient httpClient = new HttpClient();
        private string schemaText = "";


        public Main()
        {
            InitializeComponent();
            httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(10) // increase timeout to 10 minutes
            };

            this.Loaded += MainWindow_Loaded; // load schema on startup
        }



        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadSchemaAsync();
        }

        private async Task LoadSchemaAsync()
        {
            AppendMessage("system", "🔎 Fetching schema from SQL Server...");
            schemaText = await Task.Run(GetSchemaText);

            if (string.IsNullOrWhiteSpace(schemaText) || schemaText.StartsWith("-- ERROR"))
                AppendMessage("system", "❌ Failed to load schema. Please check your SQL connection.");
            else
                AppendMessage("system", "✅ Schema loaded. You can now enter your SQL requests.");
        }

        private string GetSchemaText()
        {
            try
            {
                var sb = new StringBuilder();
                using var conn = new SqlConnection(connString);
                conn.Open();

                var tables = conn.GetSchema("Tables");
                foreach (System.Data.DataRow row in tables.Rows)
                {
                    string tableName = row["TABLE_NAME"].ToString();
                    sb.AppendLine($"Table: {tableName}");

                    using var cmd = new SqlCommand(@"
                        SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE
                        FROM INFORMATION_SCHEMA.COLUMNS
                        WHERE TABLE_NAME = @table", conn);
                    cmd.Parameters.AddWithValue("@table", tableName);

                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        sb.AppendLine($"  - {reader["COLUMN_NAME"]} ({reader["DATA_TYPE"]}, {reader["IS_NULLABLE"]})");
                    }
                    sb.AppendLine();
                }
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"-- ERROR: {ex.Message}";
            }
        }

      
        private string BuildPrompt(string userRequest, string schema)
        {
            // LLaMA-style instruction block, no examples.
            return $@"
[INST]<<SYS>>
You are a T-SQL generator for Microsoft SQL Server.
Return ONLY one SQL statement. No explanations, no markdown, no tags, no labels.
Use EXACT table/column names from the schema.
If you truly cannot answer with the given schema, return a single-line comment starting with -- ERROR:
<</SYS>>

SCHEMA:
{schema}

USER REQUEST:
{userRequest}
[/INST]";
        }


        private async Task<string> GenerateSql(string userRequest)
        {
            //string prompt = BuildPrompt(userRequest, schemaText);

            //var body = new
            //{
            //    model = "llama3-trained",           // your Ollama model
            //    prompt = prompt,
            //    stream = false,
            //    options = new
            //    {
            //        temperature = 0.1,
            //        num_predict = 256
            //    }
            //};

            //var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            //var resp = await httpClient.PostAsync("http://localhost:11434/api/generate", content);
            //resp.EnsureSuccessStatusCode();

            //var respStr = await resp.Content.ReadAsStringAsync();
            //using var doc = JsonDocument.Parse(respStr);
            //var raw = doc.RootElement.GetProperty("response").GetString() ?? string.Empty;

            //return raw;

            using (var client = new HttpClient())
            {
                var requestBody = new { model = "llama3:latest-trained", stream = false, prompt = userRequest };
                var json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                //var response = await client.PostAsync("http://localhost:11434/api/generate", content);
                //var result = await response.Content.ReadAsStringAsync();
                HttpResponseMessage response = await client.PostAsync("http://localhost:11434/api/generate", content);
                string result = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(result);
                var raw = doc.RootElement.GetProperty("response").GetString() ?? string.Empty;

                return raw;

            }
            // return CleanSql(raw);
        }

        private static string CleanSql(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text ?? "";

            string s = text;

            // Remove common wrappers/tags
            s = Regex.Replace(s, @"```+sql|```+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[(?:/?SQL|/?PYTHON|/?LIST)\]", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?mi)^\s*(SQL:|T-SQL:)\s*", "");   // remove prefixes like "SQL:"

            // If the model still mixed content, try to grab the first SQL-looking statement up to semicolon
            var m = Regex.Match(s, @"\b(SELECT|WITH|INSERT|UPDATE|DELETE)\b[\s\S]*?;", RegexOptions.IgnoreCase);
            if (m.Success) s = m.Value;

            // Flatten whitespace/newlines and unescape
            s = s.Replace("\\n", " ").Replace("\r", " ").Replace("\n", " ");
            s = Regex.Replace(s, @"\s+", " ").Trim();

            // Final: ensure single trailing semicolon (optional)
            s = Regex.Replace(s, @";\s*$", ";"); // normalize
            if (!s.EndsWith(";") && Regex.IsMatch(s, @"\b(SELECT|WITH|INSERT|UPDATE|DELETE)\b", RegexOptions.IgnoreCase))
                s += ";";

            // Guard against placeholder-y junk like "SELECT * FROM MyTable;"
            if (Regex.IsMatch(s, @"\bMyTable\b", RegexOptions.IgnoreCase))
                return "-- ERROR: Model produced placeholder table name. Please refine your prompt.";

            return s;
        }



        private async void Send_Click(object sender, RoutedEventArgs e)
        {
            //string userRequest = UserInput.Text.Trim();
            //if (string.IsNullOrEmpty(userRequest)) return;

            //AppendMessage("user", userRequest);
            //UserInput.Clear();

            //AppendMessage("assistant", "🤖 Thinking...");
            //string sql = await GenerateSql(userRequest);

            //ChatPanel.Children.RemoveAt(ChatPanel.Children.Count - 1);
            //AppendMessage("assistant", sql, true);

            string userRequest = UserInput.Text.Trim();
            if (string.IsNullOrEmpty(userRequest)) return;

            AppendMessage("user", userRequest);
            UserInput.Clear();

            // Show "Thinking..." while generating SQL
            AppendMessage("assistant", "🤖 Thinking...");

            string sql = await GenerateSql(userRequest);

            // Remove "Thinking..." bubble
            ChatPanel.Children.RemoveAt(ChatPanel.Children.Count - 1);

            // Stream SQL with typing effect
            await AppendStreamingMessage("assistant", sql, isCode: true, delayMs: 25);
        }

        private void UserInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
                Send_Click(sender, e);
        }

        private async void ReloadSchema_Click(object sender, RoutedEventArgs e)
        {
            await LoadSchemaAsync();
        }

        // ✅ AppendMessage with Copy Button for SQL
        private void AppendMessage(string role, string message, bool isCode = false)
        {
            Border bubble = new Border
            {
                Background = role == "user" ? System.Windows.Media.Brushes.DodgerBlue :
                            role == "assistant" ? System.Windows.Media.Brushes.DimGray :
                            System.Windows.Media.Brushes.DarkSlateGray,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10),
                Margin = new Thickness(5),
                MaxWidth = 800,
                HorizontalAlignment = role == "user" ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };

            if (isCode && role == "assistant")
            {
                Grid grid = new Grid();
                grid.RowDefinitions.Add(new RowDefinition());
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                TextBlock textBlock = new TextBlock
                {
                    Text = message,
                    Foreground = System.Windows.Media.Brushes.White,
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontSize = 14,
                    Margin = new Thickness(0, 0, 0, 5)
                };
                Grid.SetRow(textBlock, 0);
                grid.Children.Add(textBlock);

                Button copyBtn = new Button
                {
                    Content = "📋 Copy",
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Padding = new Thickness(8, 2, 8, 2),
                    Background = System.Windows.Media.Brushes.Black,
                    Foreground = System.Windows.Media.Brushes.White,
                    FontSize = 12,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                copyBtn.Click += (s, e) =>
                {
                    Clipboard.SetText(message);
                    MessageBox.Show("SQL copied to clipboard ✅", "Copied", MessageBoxButton.OK, MessageBoxImage.Information);
                };

                Grid.SetRow(copyBtn, 1);
                grid.Children.Add(copyBtn);

                bubble.Child = grid;
            }
            else
            {
                TextBlock textBlock = new TextBlock
                {
                    Text = message,
                    Foreground = System.Windows.Media.Brushes.White,
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = isCode ? new System.Windows.Media.FontFamily("Consolas") : new System.Windows.Media.FontFamily("Segoe UI"),
                    FontSize = isCode ? 14 : 16
                };

                bubble.Child = textBlock;
            }

            ChatPanel.Children.Add(bubble);
            ChatScroll.ScrollToEnd();
        }

        private async Task AppendStreamingMessage(string role, string fullText, bool isCode = false, int delayMs = 30)
        {
            // Create bubble container
            Border bubble = new Border
            {
                Background = role == "user" ? System.Windows.Media.Brushes.DodgerBlue :
                            role == "assistant" ? System.Windows.Media.Brushes.DimGray :
                            System.Windows.Media.Brushes.DarkSlateGray,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10),
                Margin = new Thickness(5),
                MaxWidth = 700,
                HorizontalAlignment = role == "user" ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition());
            if (isCode && role == "assistant")
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock textBlock = new TextBlock
            {
                Text = "", // start empty, we'll "type" into it
                Foreground = System.Windows.Media.Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = isCode ? new System.Windows.Media.FontFamily("Consolas") : new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = isCode ? 14 : 16,
                Margin = new Thickness(0, 0, 0, 5)
            };
            Grid.SetRow(textBlock, 0);
            grid.Children.Add(textBlock);

            if (isCode && role == "assistant")
            {
                Button copyBtn = new Button
                {
                    Content = "📋 Copy",
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Padding = new Thickness(8, 2, 8, 2),
                    Background = System.Windows.Media.Brushes.Black,
                    Foreground = System.Windows.Media.Brushes.White,
                    FontSize = 12,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                copyBtn.Click += (s, e) =>
                {
                    Clipboard.SetText(fullText);
                    MessageBox.Show("SQL copied to clipboard ✅", "Copied", MessageBoxButton.OK, MessageBoxImage.Information);
                };
                Grid.SetRow(copyBtn, 1);
                grid.Children.Add(copyBtn);
            }

            bubble.Child = grid;
            ChatPanel.Children.Add(bubble);
            ChatScroll.ScrollToEnd();

            // 🔹 Typewriter effect
            foreach (char c in fullText)
            {
                textBlock.Text += c;
                ChatScroll.ScrollToEnd();
                await Task.Delay(delayMs);
            }
        }

    }
}
