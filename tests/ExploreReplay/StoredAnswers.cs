using System.Text;
using Recorder.Analysis;

namespace Recorder.ExploreReplay;

/// <summary>
/// Model answers for a replay, kept outside the repository by the hash of each question in a form that does not depend on
/// the model's provider: DIRECTORY/answers/HASH.json holds the model's answer as it gave it. A question with no stored
/// answer is written out as DIRECTORY/questions/HASH.md with its pictures as HASH-N.png beside it, its hash is written to
/// DIRECTORY/next.txt, and the replay waits until the answer is stored, as later questions depend on earlier answers. The
/// same question again gets the stored answer; a live run asks every time.
/// </summary>
public sealed class StoredAnswers(string directory)
{
    public int Reused { get; private set; }
    public int Waited { get; private set; }

    public (string Hash, string Content) Get(ModelRequest request, string what)
    {
        ArgumentNullException.ThrowIfNull(request);
        var hash = AndroidPlacementVision.QuestionSha256(request);
        var answers = Path.Combine(directory, "answers");
        var answer = Path.Combine(answers, hash + ".json");
        if (File.Exists(answer))
        {
            Reused++;
            return (hash, File.ReadAllText(answer));
        }
        var questions = Path.Combine(directory, "questions");
        Directory.CreateDirectory(questions);
        Directory.CreateDirectory(answers);
        var text = new StringBuilder();
        text.Append("# Question ").Append(hash).Append("\n\n");
        text.Append("What: ").Append(what).Append('\n');
        text.Append("Prompt: ").Append(request.PromptTemplate).Append(' ').Append(request.PromptTemplateVersion).Append('\n');
        text.Append("Answer file: ").Append(answer).Append("\n\n");
        text.Append("Pictures, in order:\n");
        foreach (var image in request.Images)
        {
            var file = Path.Combine(questions, $"{hash}-{image.Reference}.png");
            File.WriteAllBytes(file, image.Content);
            text.Append("- picture ").Append(image.Reference).Append(": ").Append(file).Append('\n');
        }
        text.Append("\n## Instructions\n\n").Append(request.Instructions).Append('\n');
        if (request.Parts is { } parts)
        {
            // A question in parts is given in its order, each picture where it is sent among the words.
            text.Append("\n## Input, in the order it is sent\n");
            foreach (var part in parts)
            {
                text.Append('\n').Append(part.Image is { } image ? $"[picture {image.Reference}]\n" : part.Text)
                    .Append(part.CachePoint ? "\n[cache point]\n" : "");
            }
            text.Append('\n');
        }
        else
        {
            text.Append("\n## Input\n\n").Append(request.Input).Append('\n');
        }
        var path = Path.Combine(questions, hash + ".md");
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(directory, "next.txt"), hash + "\n");
        Console.WriteLine($"WAITING {path}");
        Console.Out.Flush();
        while (!File.Exists(answer))
        {
            Thread.Sleep(500);
        }
        // The answer is written whole before it is renamed into place; read it once it is there.
        Waited++;
        File.Delete(Path.Combine(directory, "next.txt"));
        return (hash, File.ReadAllText(answer));
    }
}
