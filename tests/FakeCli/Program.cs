// 測試用的假 CLI：以第一個參數決定行為。
using System.Diagnostics;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);

switch (args.FirstOrDefault())
{
    case "echo":
        Console.WriteLine(string.Join("|", args.Skip(1)));
        return 0;
    case "env":
        Console.WriteLine(Environment.GetEnvironmentVariable(args[1]));
        return 0;
    case "fail":
        return 3;
    case "noisy": // stderr 塞滿管線後才回答
        Console.Error.Write(new string('x', 1 << 20));
        Console.WriteLine("answer");
        return 0;
    case "serve": // 逐行回應；收到 2 才給答案，之後不自行結束
        for (string? line; (line = Console.ReadLine()) is not null;)
        {
            Console.Error.Write(new string('x', 1 << 18));
            Console.WriteLine(line == "2" ? "answer:2" : $"notice:{line}");
        }
        Thread.Sleep(Timeout.Infinite);
        return 0;
    case "tidy": // 回答後等輸入關閉，收尾完才結束
        Console.ReadLine();
        Console.WriteLine("answer");
        Console.ReadLine();
        Thread.Sleep(300);
        File.WriteAllText(args[1], "");
        return 0;
    case "rpc": // Content-Length 格式：收到完整要求後，先送一則通知再回答，等輸入關閉才結束
        {
            using Stream input = Console.OpenStandardInput(), output = Console.OpenStandardOutput();
            var received = new List<byte>();
            while (!System.Text.Encoding.UTF8.GetString([.. received]).EndsWith('}')) received.Add((byte)input.ReadByte());
            var request = System.Text.Encoding.UTF8.GetString([.. received]).Split("\r\n\r\n");
            if (request[0] != $"Content-Length: {System.Text.Encoding.UTF8.GetByteCount(request[1])}") return 1;
            foreach (var body in new[] { """{"method":"通知"}""", """{"id":1,"result":"中文答案"}""" })
                output.Write(System.Text.Encoding.UTF8.GetBytes($"Content-Length: {System.Text.Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}"));
            output.Flush();
            input.ReadByte();
            return 0;
        }
    case "quit": // 沒回答就結束
        return 0;
    case "hang": // 帶一個子程序卡住，把兩個 pid 寫到檔案
        using (var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["sleep"]) { UseShellExecute = false })!)
            File.WriteAllText(args[1], $"{Environment.ProcessId},{child.Id}");
        Thread.Sleep(Timeout.Infinite);
        return 0;
    default:
        Thread.Sleep(Timeout.Infinite);
        return 0;
}
