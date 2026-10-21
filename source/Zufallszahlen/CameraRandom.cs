using OpenCvSharp;
using System.Text;

class Program
{
    // SECURITY WARNING: This is not a cryptographically secure random-number generator.
    // Camera pixel bits can be biased and correlated; Von Neumann extraction requires
    // suitable independence and stable-bias assumptions. No entropy estimation or
    // health tests are performed. Never use this output for keys, tokens, or other
    // security-sensitive purposes.
    static void Main()
    {
        const int framesToCapture = 10;
        var random = new Random();

        using var capture = new VideoCapture(0);
        if (!capture.IsOpened())
        {
            Console.WriteLine("Kamera nicht verfügbar.");
            return;
        }

        List<byte> rawBits = new();

        for (int i = 0; i < framesToCapture; i++)
        {
            using var frame = new Mat();
            capture.Read(frame);
            if (frame.Empty())
            {
                Console.WriteLine($"Frame {i + 1} leer, übersprungen.");
                continue;
            }

            // Verwende zufällige Auswahl von Pixeln: ca. 10% aller Pixel
            var bits = ExtractBitsFromFrame(frame, random);
            rawBits.AddRange(bits);

            Console.WriteLine($"Frame {i + 1}: {bits.Count} LSB-Bits extrahiert (nach Mischen)");
            Thread.Sleep(200);
        }

        // Wende das Von-Neumann-Whitening auf den gesamten Bitstrom an
        var whitenedBits = VonNeumannWhiten(rawBits);
        Console.WriteLine($"\n✅ Von-Neumann-gewhitete Bits: {whitenedBits.Count} Bit");

        var hex = BitsToHexString(whitenedBits);
        Console.WriteLine($"\n🔐 Zufallsdaten (Hex):\n{hex}");
    }

    // Extrahiere das LSB von ca. 10% der Pixel des Bildes und mische die Bits anschließend zufällig
    static List<byte> ExtractBitsFromFrame(Mat frame, Random random)
    {
        var bits = new List<byte>();

        for (int y = 0; y < frame.Rows; y++)
        {
            for (int x = 0; x < frame.Cols; x++)
            {
                // Mit 1/10 Wahrscheinlichkeit diesen Pixel berücksichtigen
                if (random.Next(10) == 0)
                {
                    Vec3b color = frame.At<Vec3b>(y, x);
                    byte gray = (byte)((color.Item0 + color.Item1 + color.Item2) / 3);

                    // Nur das niederwertigste Bit (LSB) extrahieren
                    bits.Add((byte)(gray & 1));
                }
            }
        }

        // Zufälliges Mischen der extrahierten Bits (Fisher-Yates-Shuffle)
        for (int i = bits.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            byte temp = bits[i];
            bits[i] = bits[j];
            bits[j] = temp;
        }
        return bits;
    }

    // Von-Neumann-Whitening: Paare 01 → 1, 10 → 0, 00/11 → ignorieren
    static List<byte> VonNeumannWhiten(List<byte> bits)
    {
        var output = new List<byte>();

        for (int i = 0; i + 1 < bits.Count; i += 2)
        {
            byte a = bits[i];
            byte b = bits[i + 1];

            if (a == 0 && b == 1)
                output.Add(1);
            else if (a == 1 && b == 0)
                output.Add(0);
            // 00 oder 11 → ignorieren
        }

        return output;
    }

    // Wandelt den Bitstrom (0/1) in einen Hexadezimal-String um
    static string BitsToHexString(List<byte> bits)
    {
        StringBuilder sb = new();
        int byteCount = bits.Count / 8;
        for (int i = 0; i < byteCount; i++)
        {
            byte b = 0;
            for (int j = 0; j < 8; j++)
            {
                b |= (byte)(bits[i * 8 + j] << (7 - j));
            }
            sb.Append(b.ToString("x2"));
        }

        return sb.ToString();
    }
}
