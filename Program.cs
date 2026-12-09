using Data;
using Microsoft.Extensions.Configuration;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Diagnostics;
using System.Drawing;

namespace SeleniumDocs.GettingStarted;


public static class TransactionBrowser
{
    public static void Main()
    {
        PdfSharpLicense.SetAgplLicense();

        var options = new ChromeOptions();
        options.AddArgument("--headless=new"); // optional for no UI

        var builder = new ConfigurationBuilder()
                .SetBasePath(Path.Combine(AppContext.BaseDirectory, ""))
                .AddJsonFile("appsettings.json", optional: true);

        var configuration = builder.Build();

        var credentials = configuration.GetSection("Credentials");
        var username = credentials.GetSection("username").Value ?? "";
        var password = credentials.GetSection("password").Value ?? "";
        var baseAddress = configuration.GetSection("BaseAddress").Value ?? "";

        var connectionString = configuration.GetConnectionString("Default");

        var db = new AppDbContext(connectionString);

        try
        {
            Console.WriteLine("Please provide a project id: ");
            var projectIdInput = Console.ReadLine();

            if (string.IsNullOrWhiteSpace(projectIdInput))
            {
                throw new Exception("Please provide a projectId");
            }

            long projectId;
            if (!Int64.TryParse(projectIdInput, out projectId))
            {
                throw new Exception("Please provide a valid projectId");
            }

            Console.WriteLine("Please provide a project name (can be partial): ");
            var projectName = Console.ReadLine();

            if (string.IsNullOrWhiteSpace(projectName))
            {
                throw new Exception("Please provide a project name");
            }

            Console.WriteLine("Retrieving Transactions..");

            var transactionIds = db.Process.Where(p => p.ProjectId == Convert.ToInt64(projectId)).Take(4).Select(p => p.Id).ToArray();

            if (!transactionIds.Any())
            {
                throw new Exception("No transactions for this projectId");
            }

            var watch = Stopwatch.StartNew();

            Console.WriteLine($"Processing {transactionIds.Length} records");

            var counter = 1;
            foreach (var id in transactionIds)
            {
                Console.WriteLine($"Processing {counter} of {transactionIds.Length} records");
                var transactionWatch = Stopwatch.StartNew();
                Capture(options, id, projectName, baseAddress, username, password);
                transactionWatch.Stop();
                var transactionDuration = TimeSpan.FromMilliseconds(transactionWatch.ElapsedMilliseconds).ToString("c");
                counter++;
                Console.WriteLine($"Transaction execution time: {transactionDuration}");
            }

            watch.Stop();
            var duration = TimeSpan.FromMilliseconds(watch.ElapsedMilliseconds).ToString("c");

            Console.WriteLine($"All complete!");
            Console.WriteLine($"Execution time: {duration}");
        }
        catch (Exception err)
        {
            Console.WriteLine(err.Message);
        }
        finally
        {
            db.Dispose();
        }
    }

    private static void Capture(ChromeOptions options, long transactionId, string projectName, string baseAddress, string username, string password)
    {
        var driver = new ChromeDriver(options);

        try
        {
            Console.WriteLine("Navigating..");

            driver.Navigate().GoToUrl(baseAddress);

            Console.WriteLine("Logging in..");

            var title = driver.Title;

            Thread.Sleep(1000);

            #region login
            var userNameTextBox = driver.FindElement(By.Id("un"));
            var passwordTextBox = driver.FindElement(By.Id("pwd"));

            userNameTextBox.SendKeys(username);
            passwordTextBox.SendKeys(password);

            var submitButton = driver.FindElement(By.CssSelector("button[type='submit']"));
            submitButton.Click();
            #endregion

            // Get full document dimensions
            var width = Convert.ToInt32(driver.ExecuteScript(
                "return document.documentElement.scrollWidth"));
            var height = Convert.ToInt32(driver.ExecuteScript(
                "return document.documentElement.scrollHeight"));

            Console.WriteLine("Processing transaction: " + transactionId);

            driver.Navigate().GoToUrl(baseAddress + "readtransaction/" + transactionId);

            Thread.Sleep(7000);

            WaitWhileLoading(driver);

            WebDriverWait wait = new WebDriverWait(driver, TimeSpan.FromMilliseconds(7000));
            var header = wait.Until(c => c.FindElement(By.TagName("h2")));

            #region expand
            var extrasButton = driver.FindElement(By.Id("dropdownMenu1"));
            extrasButton.Click();

            var allMessagesLink = wait.Until(c => c.FindElement(By.CssSelector("li[ng-hide='showAllTransactionHeaders'] a[ng-click='onOpenTransactionHeadersClick()']")));
            allMessagesLink.Click();

            WaitWhileLoading(driver);

            extrasButton.Click();

            var unfoldLink = wait.Until(c => c.FindElement(By.CssSelector("li[ng-show='showAllTransactionHeaders'] a[ng-click='unfold()']")));
            unfoldLink.Click();
            #endregion

            WaitWhileLoading(driver);

            var contentHeight = Convert.ToInt32(driver.ExecuteScript(
                "return document.getElementsByClassName('panel-body')[0].scrollHeight")) + 250;

            // Resize browser window to match
            driver.Manage().Window.Size = new Size(width, contentHeight);

            var path = Save(driver, header.Text + $" ({transactionId})");

            SaveImageAsPdf(path, path.Replace("png", "pdf"), width, contentHeight, true);

            Console.WriteLine("Transaction snapshot saved to " + path);

            Console.WriteLine("Complete transaction: " + transactionId);
        }
        catch
        {
            throw;
        }
        finally
        {
            driver.Close();
        }
    }

    private static void WaitWhileLoading(IWebDriver driver)
    {
        var t = driver.FindElement(By.CssSelector("spinner.dark-spinner"));
        while (t.Displayed)
        {
            Thread.Sleep(1000);
        }
    }

    public static string Save(IWebDriver driver, string name)
    {
        string folder = Path.Combine(
            AppContext.BaseDirectory,
            "Screenshots");

        Directory.CreateDirectory(folder);

        string safeName = string.Join(
            "_",
            name.Split(Path.GetInvalidFileNameChars()));

        string path = Path.Combine(
            folder,
            $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}.png");

        ((ITakesScreenshot)driver)
            .GetScreenshot()
            .SaveAsFile(path);

        return path;
    }

    public static void SaveImageAsPdf(string imageFileName, string pdfFileName, int width = 800, int height = 600, bool deleteImage = false)
    {
        using (var document = new PdfDocument())
        {
            PdfPage page = document.AddPage();
            using (XImage img = XImage.FromFile(imageFileName))
            {
                page.Width = width;
                page.Height = height;
                XGraphics gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(img, 0, 0, width, height);
            }
            document.Save(pdfFileName);
        }
        if (deleteImage) File.Delete(imageFileName);
    }
}