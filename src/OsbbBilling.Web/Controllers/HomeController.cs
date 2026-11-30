using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OsbbBilling.Web.Models;

namespace OsbbBilling.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => View();

    [AllowAnonymous, IgnoreAntiforgeryToken]
    public IActionResult Status(int code)
    {
        var (title, message) = code switch
        {
            400 => ("Не вдалося обробити запит", "Перевірте введені дані та повторіть дію."),
            403 => ("Доступ обмежено", "Ваш обліковий запис не має доступу до цієї сторінки."),
            405 => ("Дія недоступна", "Поверніться до кабінету та скористайтеся доступними кнопками."),
            429 => ("Забагато спроб", "Зачекайте хвилину та спробуйте ще раз."),
            _ => ("Сторінку не знайдено", "Перевірте посилання або поверніться до свого кабінету.")
        };
        if (code is not (400 or 403 or 404 or 405 or 429)) code = 404;
        Response.StatusCode = code;
        return View(new StatusPageViewModel { StatusCode = code, Title = title, Message = message });
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    [AllowAnonymous]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
