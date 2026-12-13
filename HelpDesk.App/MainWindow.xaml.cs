using HelpDesk.Core.Entities;
using HelpDesk.Core.Enums;
using HelpDesk.Core.Exceptions;
using HelpDesk.Core.Services;
using HelpDesk.Data;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Microsoft.Extensions.Configuration;

namespace HelpDesk.App
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly TicketService _ticketService;
        private readonly TicketRepository _ticketRepo;
        private readonly EmployeeRepository _employeeRepo;
        private readonly EquipmentRepository _equipmentRepo;
        private readonly SlaCalculator _slaCalculator;

        private List<Ticket> _allTickets = new();
        private List<Employee> _employees = new();
        private List<Equipment> _equipments = new();
        public MainWindow()
        {
            InitializeComponent();
            var config = new ConfigurationBuilder()
           .AddJsonFile("appsettings.Development.json", optional: true)
           .AddUserSecrets<MainWindow>(optional: true)
           .Build();

            var connString = config.GetConnectionString("HelpDesk")
                ?? "Host=localhost;Port=5432;Database=pr4;Username=postgres;Password=1111";

            _ticketRepo = new TicketRepository(connString);
            _employeeRepo = new EmployeeRepository(connString);
            _equipmentRepo = new EquipmentRepository(connString);
            _slaCalculator = new SlaCalculator();

            _ticketService = new TicketService(
                _ticketRepo,
                _employeeRepo,
                _equipmentRepo,
                new StatusTransitionValidator(),
                _slaCalculator);

            InitComboBoxes();
            Loaded += async (_, _) => await LoadAllDataAsync();
        }

        private void InitComboBoxes()
        {
            FilterStatusBox.Items.Add("Все");
            foreach (var s in Enum.GetValues<Status>())
            {
                FilterStatusBox.Items.Add(s);
                TargetStatusBox.Items.Add(s);
            }
            FilterStatusBox.SelectedIndex = 0;
            TargetStatusBox.SelectedIndex = 0;

            FilterPriorityBox.Items.Add("Все");
            foreach (var p in Enum.GetValues<Priority>())
            {
                FilterPriorityBox.Items.Add(p);
                CreatePriorityBox.Items.Add(p);
            }
            FilterPriorityBox.SelectedIndex = 0;
            CreatePriorityBox.SelectedItem = Priority.Normal;
        }

        private async Task LoadAllDataAsync()
        {
            try
            {
                _employees = (await _employeeRepo.GetActiveAsync()).ToList();
                _equipments = (await _equipmentRepo.GetActiveAsync()).ToList();
                _allTickets = (await _ticketRepo.GetAllAsync()).ToList();

                var safeEmployees = _employees ?? new List<Employee>();// Ошибка B1
                EmployeesGrid.ItemsSource = safeEmployees;
                AssignEmployeeBox.ItemsSource = safeEmployees;
                CreateAuthorBox.ItemsSource = safeEmployees;
                CreateAssigneeBox.ItemsSource = safeEmployees;
                CreateEquipmentBox.ItemsSource = _equipments;

                var filterList = new List<Employee> { new() { Id = -1, FullName = "Все" } };
                filterList.AddRange(safeEmployees);
                FilterAssigneeBox.ItemsSource = filterList;
                FilterAssigneeBox.SelectedIndex = 0;

                if (CreateAuthorBox.Items.Count > 0) CreateAuthorBox.SelectedIndex = 0;
                if (CreateEquipmentBox.Items.Count > 0) CreateEquipmentBox.SelectedIndex = 0;

                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки данных из БД: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyFilters()
        {
            if (_allTickets == null) return;

            IEnumerable<Ticket> query = _allTickets;

            if (FilterStatusBox.SelectedItem is Status selectedStatus)
                query = query.Where(t => t.Status == selectedStatus);

            if (FilterPriorityBox.SelectedItem is Priority selectedPriority)
                query = query.Where(t => t.Priority == selectedPriority);

            if (FilterAssigneeBox.SelectedItem is Employee emp && emp.Id != -1)
                query = query.Where(t => t.AssigneeId == emp.Id);

            var nowUtc = DateTimeOffset.UtcNow;
            var empMap = _employees.ToDictionary(e => e.Id, e => e.FullName);

            var viewModels = query.Select(t =>
            {
                var deadline = _slaCalculator.CalculateSlaDeadline(t.CreatedAt, t.Priority);
                var isOverdue = _slaCalculator.IsOverdue(t.CreatedAt, t.Priority, t.Status, nowUtc);
                return new TicketRowViewModel
                {
                    Id = t.Id,
                    Title = t.Title,
                    Priority = t.Priority,
                    Status = t.Status,
                    AssigneeName = t.AssigneeId.HasValue && empMap.TryGetValue(t.AssigneeId.Value, out var name) ? name : "—",
                    CreatedAtUtc = t.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm"),
                    SlaDeadlineUtc = deadline.ToUniversalTime().ToString("yyyy-MM-dd HH:mm"),
                    OverdueText = isOverdue ? "ДА" : "Нет"
                };
            }).ToList();

            TicketsGrid.ItemsSource = viewModels;
        }

        private void Filter_Changed(object sender, SelectionChangedEventArgs e) => ApplyFilters();

        private void ResetFilters_Click(object sender, RoutedEventArgs e)
        {
            FilterStatusBox.SelectedIndex = 0;
            FilterPriorityBox.SelectedIndex = 0;
            FilterAssigneeBox.SelectedIndex = 0;
            ApplyFilters();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAllDataAsync();

        private async void CreateTicket_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (CreateAuthorBox.SelectedItem is not Employee author ||
                    CreateEquipmentBox.SelectedItem is not Equipment equipment ||
                    CreatePriorityBox.SelectedItem is not Priority priority)
                {
                    MessageBox.Show("Выберите автора, оборудование и приоритет.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var ticket = new Ticket
                {
                    AuthorId = author.Id,
                    EquipmentId = equipment.Id,
                    AssigneeId = (CreateAssigneeBox.SelectedItem as Employee)?.Id,
                    Priority = priority,
                    Title = CreateTitleBox.Text,
                    Description = CreateDescriptionBox.Text
                };

                var id = await _ticketService.CreateTicketAsync(ticket);
                MessageBox.Show($"Заявка №{id} успешно создана!", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);

                CreateTitleBox.Clear();
                CreateDescriptionBox.Clear();
                CreateAssigneeBox.SelectedIndex = -1;
                await LoadAllDataAsync();
            }
            catch (Exception ex) when (ex is DomainException or NotFoundException)
            {
                MessageBox.Show(ex.Message, "Ошибка валидации", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Системная ошибка: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ChangeStatus_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (TicketsGrid.SelectedItem is not TicketRowViewModel selected)
                {
                    MessageBox.Show("Выберите заявку в таблице.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var newStatus = (Status)TargetStatusBox.SelectedItem;
                int actorId = _employees.FirstOrDefault()?.Id ?? 1;

                await _ticketService.ChangeStatusAsync(selected.Id, newStatus, actorId);
                MessageBox.Show($"Статус заявки №{selected.Id} изменён на {newStatus}.", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                await LoadAllDataAsync();
            }
            catch (Exception ex) when (ex is DomainException or NotFoundException)
            {
                MessageBox.Show(ex.Message, "Недопустимая операция", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка БД: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void AssignExecutor_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (TicketsGrid.SelectedItem is not TicketRowViewModel selected ||
                    AssignEmployeeBox.SelectedItem is not Employee emp)
                {
                    MessageBox.Show("Выберите заявку и исполнителя.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                await _ticketService.AssignExecutorAsync(selected.Id, emp.Id);
                MessageBox.Show($"Исполнитель {emp.FullName} назначен на заявку №{selected.Id}.", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                await LoadAllDataAsync();
            }
            catch (Exception ex) when (ex is DomainException or NotFoundException)
            {
                MessageBox.Show(ex.Message, "Ошибка операции", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void SoftDeleteEmployee_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (EmployeesGrid.SelectedItem is not Employee emp)
                {
                    MessageBox.Show("Выберите сотрудника для удаления.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                await _ticketService.SoftDeleteEmployeeAsync(emp.Id);
                MessageBox.Show($"Сотрудник {emp.FullName} помечен как удалённый (is_deleted = true).", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                await LoadAllDataAsync();
            }
            catch (Exception ex) when (ex is DomainException or NotFoundException)
            {
                MessageBox.Show(ex.Message, "Удаление запрещено", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        private async void BuildReport_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var stats = await _ticketService.GetStatisticsAsync();
                var overdue = (await _ticketService.GetOverdueTicketsAsync()).ToList();
                var sb = new StringBuilder();
                sb.AppendLine("=== ОТЧЁТ ПО ЗАЯВКАМ ===");
                sb.AppendLine($"Дата формирования (UTC): {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine();
                sb.AppendLine("Количество заявок по статусам:");
                foreach (var kv in stats.CountByStatus)
                    sb.AppendLine($"  - {kv.Key,-12}: {kv.Value}");
                sb.AppendLine();
                sb.AppendLine($"Среднее время решения (ч): {stats.AverageResolutionHours:F2}");
                sb.AppendLine($"Всего просроченных заявок: {stats.OverdueCount}");
                if (overdue.Any())
                {
                    sb.AppendLine("\nСписок просроченных заявок:");
                    foreach (var t in overdue)
                        sb.AppendLine($"  * №{t.Id} [{t.Priority}] {t.Title} (создана {t.CreatedAt:yyyy-MM-dd HH:mm} UTC)");
                }
                ReportOutputBox.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка формирования отчёта: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        private class TicketRowViewModel
        {
            public int Id { get; set; }
            public string Title { get; set; } = string.Empty;
            public Priority Priority { get; set; }
            public Status Status { get; set; }
            public string AssigneeName { get; set; } = string.Empty;
            public string CreatedAtUtc { get; set; } = string.Empty;
            public string SlaDeadlineUtc { get; set; } = string.Empty;
            public string OverdueText { get; set; } = string.Empty;
        }
    }
}
    