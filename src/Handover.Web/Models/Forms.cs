using System.ComponentModel.DataAnnotations;

namespace Handover.Web.Models;

// What the forms send. The attributes are checked on the server, and Razor uses them to build the inputs.

public class LoginForm
{
    [Required, StringLength(100), Display(Name = "User name")] public string UserName { get; set; } = "";
    [Required, StringLength(200), DataType(DataType.Password)] public string Password { get; set; } = "";
}

public class NewClientForm
{
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [Required, StringLength(100), Display(Name = "Account manager")] public string AccountManager { get; set; } = "";
    [Required, DataType(DataType.Date), Display(Name = "Target go-live date")] public DateTime? TargetGoLiveOn { get; set; }
}

public class SettingAnswer
{
    public int SettingId { get; set; }
    [StringLength(200)] public string? Value { get; set; }
}

public class NewTicketForm
{
    [Required, Display(Name = "Client")] public int? ClientId { get; set; }
    [Required, StringLength(150)] public string Title { get; set; } = "";
    [Required, StringLength(2000), Display(Name = "What happened?"), DataType(DataType.MultilineText)] public string Description { get; set; } = "";
    [Required, Range(1, 3)] public int? Priority { get; set; }
}

public class TicketUpdateForm
{
    [Required] public string Version { get; set; } = "";
    [Required, StringLength(2000)] public string Note { get; set; } = "";
}
