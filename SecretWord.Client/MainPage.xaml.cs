using System.Collections.ObjectModel;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SecretWord.Client;

public partial class MainPage : ContentPage
{
    private readonly ObservableCollection<string> _history = [];
    private TcpClient? _client;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private bool _gameFinished = true;

    public MainPage()
    {
        InitializeComponent();
        HistoryView.ItemsSource = _history;
    }

    private async void OnConnectClicked(object? sender, EventArgs e)
    {
        if (!int.TryParse(PortEntry.Text, out var port))
        {
            await DisplayAlertAsync("Помилка", "Порт має бути числом.", "OK");
            return;
        }

        await ConnectAsync(HostEntry.Text?.Trim() ?? "127.0.0.1", port);
    }

    private async void OnNewGameClicked(object? sender, EventArgs e)
    {
        await SendCommandAsync("NEW");
    }

    private async void OnGuessClicked(object? sender, EventArgs e)
    {
        var letter = LetterEntry.Text?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(letter))
        {
            return;
        }

        await SendCommandAsync($"GUESS:{letter[0]}");
        LetterEntry.Text = string.Empty;
    }

    private void OnLetterTextChanged(object? sender, TextChangedEventArgs e)
    {
        GuessButton.IsEnabled = !_gameFinished && !string.IsNullOrWhiteSpace(e.NewTextValue);
    }

    private async Task ConnectAsync(string host, int port)
    {
        SetBusy(true, "Підключення...");

        try
        {
            CloseConnection();

            _client = new TcpClient();
            await _client.ConnectAsync(host, port);

            var stream = _client.GetStream();
            _reader = new StreamReader(stream, Encoding.UTF8);
            _writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

            var state = await ReadStateAsync();
            if (state is null)
            {
                throw new IOException("Сервер не надіслав стан гри.");
            }

            ApplyState(state);
            ConnectButton.Text = "Перепідключитись";
            NewGameButton.IsEnabled = true;
            LetterEntry.IsEnabled = true;
            LetterEntry.Focus();
        }
        catch (Exception ex)
        {
            CloseConnection();
            StatusLabel.Text = "Немає підключення";
            await DisplayAlertAsync("Не вдалося підключитись", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SendCommandAsync(string command)
    {
        if (_writer is null)
        {
            await DisplayAlertAsync("Немає підключення", "Спочатку підключіться до сервера.", "OK");
            return;
        }

        SetBusy(true, "Очікую сервер...");

        try
        {
            await _writer.WriteLineAsync(command);
            var state = await ReadStateAsync();
            if (state is not null)
            {
                ApplyState(state);
            }
        }
        catch (Exception ex)
        {
            CloseConnection();
            StatusLabel.Text = "З'єднання втрачено";
            await DisplayAlertAsync("Помилка мережі", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<GameResponse?> ReadStateAsync()
    {
        if (_reader is null)
        {
            return null;
        }

        var line = await _reader.ReadLineAsync();
        return line is null ? null : JsonSerializer.Deserialize<GameResponse>(line);
    }

    private void ApplyState(GameResponse state)
    {
        _gameFinished = state.IsFinished;

        BoardLabel.Text = state.Board;
        AttemptsLabel.Text = $"Спроби: {state.AttemptsLeft}/{state.MaxAttempts}";
        StatusLabel.Text = state.Message;
        StatusLabel.TextColor = state.IsFinished
            ? state.IsWon ? Color.FromArgb("#15803D") : Color.FromArgb("#B91C1C")
            : Color.FromArgb("#0F766E");

        _history.Clear();
        foreach (var item in state.History)
        {
            _history.Add(item);
        }

        LetterEntry.IsEnabled = !state.IsFinished && _writer is not null;
        GuessButton.IsEnabled = !state.IsFinished && !string.IsNullOrWhiteSpace(LetterEntry.Text);
    }

    private void SetBusy(bool isBusy, string? message = null)
    {
        ConnectButton.IsEnabled = !isBusy;
        NewGameButton.IsEnabled = !isBusy && _writer is not null;
        GuessButton.IsEnabled = !isBusy && !_gameFinished && !string.IsNullOrWhiteSpace(LetterEntry.Text);

        if (message is not null)
        {
            StatusLabel.Text = message;
        }
    }

    private void CloseConnection()
    {
        _reader?.Dispose();
        _writer?.Dispose();
        _client?.Close();

        _reader = null;
        _writer = null;
        _client = null;
        _gameFinished = true;
        LetterEntry.IsEnabled = false;
        GuessButton.IsEnabled = false;
        NewGameButton.IsEnabled = false;
    }
}

sealed record GameResponse(
    string Board,
    int AttemptsLeft,
    int MaxAttempts,
    IReadOnlyList<string> History,
    string Message,
    bool IsFinished,
    bool IsWon,
    string? SecretWord);
