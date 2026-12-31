using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace MhxyTools.Quiz {
    sealed class Question {
        public readonly string Category, Prompt, Answer;
        public readonly string SearchPrompt, SearchAnswer;

        public Question(string category, string prompt, string answer) {
            Category = category;
            Prompt = prompt;
            Answer = answer;
            SearchPrompt = QuizBank.Normalize(prompt);
            SearchAnswer = QuizBank.Normalize(answer);
        }

        public override string ToString() {
            return Prompt + "　答案：" + Answer;
        }
    }

    sealed class QuizBank {
        const int Ok = 0, Row = 100, Done = 101, ReadOnly = 1;
        readonly List<Question> questions;
        public int Count { get { return questions.Count; } }

        QuizBank(List<Question> questions) {
            this.questions = questions;
        }

        public static QuizBank Load() {
            var path = Path.Combine(Path.GetTempPath(), "mhxy-quiz-" + Guid.NewGuid().ToString("N") + ".sqlite3");
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("MhxyQuiz.Bank")) {
                if (resource == null) throw new InvalidDataException("找不到内置的科举题库。");
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    try {
                        resource.CopyTo(file);
                    } catch {
                        file.Close();
                        File.Delete(path);
                        throw;
                    }
                }
            }
            try {
                return new QuizBank(ReadQuestions(path));
            } finally {
                File.Delete(path);
            }
        }

        static List<Question> ReadQuestions(string path) {
            IntPtr database, statement = IntPtr.Zero;
            int code = sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out database, ReadOnly, IntPtr.Zero);
            try {
                Check(code, database, Ok);
                var query = Encoding.UTF8.GetBytes("SELECT category, question, answer FROM questions ORDER BY id\0");
                Check(sqlite3_prepare_v2(database, query, -1, out statement, IntPtr.Zero), database, Ok);
                var found = new List<Question>();
                while ((code = sqlite3_step(statement)) == Row)
                    found.Add(new Question(Column(statement, 0), Column(statement, 1), Column(statement, 2)));
                Check(code, database, Done);
                return found;
            } finally {
                if (statement != IntPtr.Zero) sqlite3_finalize(statement);
                if (database != IntPtr.Zero) sqlite3_close(database);
            }
        }

        public List<Question> Search(string input) {
            var term = Normalize(input);
            if (term.Length == 0) return new List<Question>();
            return questions.Where(item =>
                    item.SearchPrompt.IndexOf(term, StringComparison.Ordinal) >= 0 ||
                    item.SearchAnswer.IndexOf(term, StringComparison.Ordinal) >= 0)
                .OrderBy(item => SearchOrder(item, term))
                .ThenBy(item => item.Prompt.Length)
                .ToList();
        }

        static int SearchOrder(Question item, string term) {
            if (item.SearchPrompt == term) return 0;
            if (item.SearchPrompt.StartsWith(term, StringComparison.Ordinal)) return 1;
            if (item.SearchAnswer == term) return 2;
            return item.SearchPrompt.IndexOf(term, StringComparison.Ordinal) >= 0 ? 3 : 4;
        }

        internal static string Normalize(string text) {
            if (String.IsNullOrWhiteSpace(text)) return String.Empty;
            return new string(text.Normalize(NormalizationForm.FormKC).Where(c => !Char.IsWhiteSpace(c) && !Char.IsPunctuation(c))
                .Select(Char.ToLowerInvariant).ToArray());
        }

        static string Column(IntPtr statement, int index) {
            var text = sqlite3_column_text16(statement, index);
            return text == IntPtr.Zero ? String.Empty : Marshal.PtrToStringUni(text, sqlite3_column_bytes16(statement, index) / 2);
        }

        static void Check(int code, IntPtr database, int expected) {
            if (code == expected) return;
            var detail = database == IntPtr.Zero ? null : Marshal.PtrToStringUni(sqlite3_errmsg16(database));
            throw new InvalidDataException("无法读取题库（SQLite " + code + "）。" + (detail ?? String.Empty));
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_open_v2(byte[] name, out IntPtr database, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_prepare_v2(IntPtr database, byte[] query, int length, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_close(IntPtr database);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_column_text16(IntPtr statement, int index);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_column_bytes16(IntPtr statement, int index);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_errmsg16(IntPtr database);
    }
}
