using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProWiredKeyAssignmentResult
    {
        internal F87ProWiredKeyAssignmentResult(
            int appliedKeyCount,
            string candidateReportPath,
            bool usedLocalMirror)
        {
            AppliedKeyCount = appliedKeyCount;
            CandidateReportPath = candidateReportPath;
            UsedLocalMirror = usedLocalMirror;
        }

        public int AppliedKeyCount { get; private set; }
        public string CandidateReportPath { get; private set; }
        public bool UsedLocalMirror { get; private set; }
    }

    public sealed class F87ProWiredKeyAssignmentException : IOException
    {
        internal F87ProWiredKeyAssignmentException(
            string candidateReportPath,
            Exception innerException)
            : base(
                "Windows did not confirm the keybind SET_REPORT call; device state is unknown.",
                innerException)
        {
            CandidateReportPath = candidateReportPath;
        }

        public string CandidateReportPath { get; private set; }
    }

    public sealed class F87ProWiredKeyAssignmentService
    {
        private readonly IHidFeatureReportTransport _transport;
        private readonly string _candidateDirectory;

        public F87ProWiredKeyAssignmentService(
            IHidFeatureReportTransport transport,
            string candidateDirectory)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            if (String.IsNullOrWhiteSpace(candidateDirectory))
            {
                throw new ArgumentException(
                    "A local candidate report directory is required.",
                    "candidateDirectory");
            }

            _transport = transport;
            _candidateDirectory = candidateDirectory;
        }

        public async Task<F87ProWiredKeyAssignmentResult> ApplyDraftAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            int appliedKeyCount;
            byte[] baseReport = LoadLocalMirror(endpoint);
            bool usedLocalMirror = baseReport != null;
            if (baseReport == null)
            {
                baseReport =
                    F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            }
            byte[] report = F87ProWiredKeyAssignmentCodec.CreateDraftReport(
                draft,
                baseReport,
                out appliedKeyCount);
            string candidatePath = SaveCandidateReport(report);
            try
            {
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    timeout,
                    cancellationToken).ConfigureAwait(false))
                {
                    await _transport.SetFeatureReportAsync(
                        endpoint,
                        report,
                        timeout,
                        cancellationToken).ConfigureAwait(false);
                }

                TrySaveLocalMirror(endpoint, report);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new F87ProWiredKeyAssignmentException(
                    candidatePath,
                    error);
            }

            return new F87ProWiredKeyAssignmentResult(
                appliedKeyCount,
                candidatePath,
                usedLocalMirror);
        }

        private string SaveCandidateReport(byte[] report)
        {
            Directory.CreateDirectory(_candidateDirectory);
            string path = Path.Combine(
                _candidateDirectory,
                String.Format(
                    CultureInfo.InvariantCulture,
                    "aula-f87pro-wired-key-candidate-{0:yyyyMMdd-HHmmssfff}-{1}.bin",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            File.WriteAllBytes(path, report);
            return path;
        }

        private byte[] LoadLocalMirror(HidEndpoint endpoint)
        {
            string path = GetLocalMirrorPath(endpoint);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                byte[] report = File.ReadAllBytes(path);
                return F87ProWiredKeyAssignmentCodec.IsValidReport(
                    report,
                    F87KeyAssignmentLayer.Key)
                    ? report
                    : null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private void TrySaveLocalMirror(
            HidEndpoint endpoint,
            byte[] report)
        {
            string destination = GetLocalMirrorPath(endpoint);
            string temporary = destination + "." +
                Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(_candidateDirectory);
                using (FileStream stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    stream.Write(report, 0, report.Length);
                    stream.Flush(true);
                }

                if (File.Exists(destination))
                {
                    File.Replace(temporary, destination, null);
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            catch (IOException)
            {
                // The candidate report is already preserved; a mirror is
                // only a convenience for the next local edit.
            }
            catch (UnauthorizedAccessException)
            {
                // A failed local mirror must not turn a successful HID call
                // into an ambiguous device result.
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        private string GetLocalMirrorPath(HidEndpoint endpoint)
        {
            return Path.Combine(
                _candidateDirectory,
                "aula-f87pro-wired-key-mirror-" +
                endpoint.DescriptorIdentity.Replace(':', '-') +
                ".bin");
        }
    }
}
