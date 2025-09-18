using Microsoft.SqlServer.Server;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace AI_APP_Platform
{
    /// <summary>
    /// Interaction logic for SQLCoder.xaml
    /// </summary>
    public partial class SQLCoder : Window
    {
        private readonly string modelfile = "Modelfile";
        private readonly string modelName = "llama3:latest-trained";

        public SQLCoder()
        {
            InitializeComponent();
        }

        // Update Schema + Rebuild Model (button click)
        private async void UpdateSchema_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                StatusBlock.Text = "📡 Reading schema...";

                // READ UI value on UI thread first (avoids cross-thread access)
                string connStr = "SERVER = localhost; DATABASE = DB; UID = SuperAdmin; PWD = superadmin123#";
                if (string.IsNullOrEmpty(connStr))
                {
                    StatusBlock.Text = "❌ Connection string is empty.";
                    return;
                }

                // Extract schema on background thread
                string schemaText = await Task.Run(() => GetDatabaseSchema(connStr));
                StatusBlock.Text = "✅ Schema extracted.";

                // Build Modelfile content using normal string with escaped quotes
                // Note: \"\"\" in C# string becomes """ in the written file
                string modelfileContent =
                    "FROM llama3\n\n" +
                    "PARAMETER temperature 0.1\n\n" +
                    "SYSTEM \"\"\"\n" +
                    "You are an expert SQL query generator.\n" +
                    "Always return ONLY valid T-SQL for Microsoft SQL Server.\n\n" +
                    "Use the following database schema:\n\n" +
                    schemaText + "\n" +
                    "\"\"\"\n";

                // Write Modelfile (UTF8)
                File.WriteAllText(modelfile, modelfileContent, Encoding.UTF8);
                StatusBlock.Text = "⚙️ Modelfile written.";

                // Optional: show modelfile top-lines for debugging
                Dispatcher.Invoke(() =>
                {
                    ResponseBox.Clear();
                    ResponseBox.AppendText("---- Modelfile preview (first 200 chars) ----\n");
                    ResponseBox.AppendText(modelfileContent.Length > 3000
                        ? modelfileContent.Substring(0, 3000)
                        : modelfileContent);
                    ResponseBox.AppendText("\n---------------------------------------------\n\n");
                });

                // Rebuild Ollama model (run on background thread)
                StatusBlock.Text = "⚙️ Rebuilding Ollama model...";
                await Task.Run(() => RunCommand("ollama", $"create {modelName} -f ./{modelfile}"));

                StatusBlock.Text = $"🎉 Model '{modelName}' updated successfully!";
            }
            catch (Exception ex)
            {
                StatusBlock.Text = $"❌ Error: {ex.Message}";
            }
        }

        // Send prompt -> call Ollama HTTP API
        private async void SendPrompt_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string prompt = PromptBox.Text;
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    StatusBlock.Text = "❌ Please enter a prompt.";
                    return;
                }

                StatusBlock.Text = "🤖 Querying Ollama...";
                ResponseBox.Clear();

                string response = await QueryOllamaAsync(modelName, prompt);

                // Show response on UI thread
                Dispatcher.Invoke(() =>
                {
                    ResponseBox.AppendText(response);
                    ResponseBox.ScrollToEnd();
                });

                StatusBlock.Text = "✅ Response received.";
            }
            catch (Exception ex)
            {
                StatusBlock.Text = $"❌ Error: {ex.Message}";
            }
        }

        // Extract DB Schema (synchronous; run on background thread)
        private string GetDatabaseSchema(string connectionString)
        {
            var sb = new StringBuilder();

            string query = @"SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE
                             FROM INFORMATION_SCHEMA.COLUMNS
                             ORDER BY TABLE_NAME, ORDINAL_POSITION;";

            using (SqlConnection conn = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    string lastTable = null;
                    while (reader.Read())
                    {
                        string table = reader.GetString(0);
                        string column = reader.GetString(1);
                        string type = reader.GetString(2);

                        if (table != lastTable)
                        {
                            if (lastTable != null) sb.AppendLine(")");
                            sb.AppendLine($"{table}(");
                            lastTable = table;
                        }

                        sb.AppendLine($"  {column} {type},");
                    }
                    if (lastTable != null) sb.AppendLine(")");
                }
            }

            return sb.ToString();
        }

        // Run a command and stream stdout/stderr to ResponseBox safely
        private void RunCommand(string command, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = command,
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var process = new Process { StartInfo = psi })
            {
                process.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    Dispatcher.Invoke(() =>
                    {
                        ResponseBox.AppendText(e.Data + Environment.NewLine);
                        ResponseBox.ScrollToEnd();
                    });
                };

                process.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    Dispatcher.Invoke(() =>
                    {
                        ResponseBox.AppendText("ERR: " + e.Data + Environment.NewLine);
                        ResponseBox.ScrollToEnd();
                    });
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                process.WaitForExit();
            }
        }

        // Query Ollama via HTTP API (simple JSON body)
        private async Task<string> QueryOllamaAsync(string model, string prompt)
        {
            using (var client = new HttpClient())
            {
                var requestBody = new { model = model, stream = false, prompt = prompt };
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
        }
    }
}
