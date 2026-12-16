// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System;

namespace ExponentialCMS.Client
{
    /// <summary>
    /// The server answered with an error. When it sent an RFC 9457 problem (application/problem+json), it is in
    /// <see cref="Problem"/>; the subclass says which kind of error it is, so callers can catch just one:
    /// <see cref="ExponentialBadRequestException"/> (400), <see cref="ExponentialUnauthorizedException"/> (401),
    /// <see cref="ExponentialForbiddenException"/> (403), <see cref="ExponentialNotFoundException"/> (404),
    /// <see cref="ExponentialNotAcceptableException"/> (406), <see cref="ExponentialRateLimitedException"/> (429),
    /// <see cref="ExponentialDisabledException"/> (the API is switched off) and <see cref="ExponentialServerException"/> (5xx).
    /// </summary>
    public class ExponentialApiException : Exception
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        /// <param name="message">The message; default: from the problem.</param>
        /// <param name="innerException">The cause, if any.</param>
        public ExponentialApiException(int statusCode, Problem? problem, string? responseBody, string? message = null, Exception? innerException = null)
            : base(message ?? BuildMessage(statusCode, problem), innerException)
        {
            StatusCode = statusCode;
            Problem = problem;
            ResponseBody = responseBody;
        }

        /// <summary>The HTTP status of the answer.</summary>
        public int StatusCode { get; }

        /// <summary>The RFC 9457 problem the server sent; null when the body was not one.</summary>
        public Problem? Problem { get; }

        /// <summary>The problem code (<see cref="ProblemCodes"/>: not_found, unauthorized ...), when there is a problem.</summary>
        public string? Code => Problem?.Code;

        /// <summary>The request id of the server, to find the request in its log.</summary>
        public string? RequestId => Problem?.RequestId;

        /// <summary>The address the request was sent to.</summary>
        public Uri? RequestUri { get; internal set; }

        /// <summary>The start of the body of the answer (at most 2000 characters).</summary>
        public string? ResponseBody { get; }

        /// <summary>Creates the exception of the kind the status and the problem code name.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        /// <param name="retryAfter">The Retry-After of the answer, if any.</param>
        /// <param name="requestUri">The address the request was sent to.</param>
        /// <returns>The exception to throw.</returns>
        public static ExponentialApiException Create(int statusCode, Problem? problem, string? responseBody, TimeSpan? retryAfter = null, Uri? requestUri = null)
        {
            ExponentialApiException exception = (problem?.Code) switch
            {
                ProblemCodes.BadRequest => new ExponentialBadRequestException(statusCode, problem, responseBody),
                ProblemCodes.Unauthorized => new ExponentialUnauthorizedException(statusCode, problem, responseBody),
                ProblemCodes.Forbidden => new ExponentialForbiddenException(statusCode, problem, responseBody),
                ProblemCodes.NotFound => new ExponentialNotFoundException(statusCode, problem, responseBody),
                ProblemCodes.NotAcceptable => new ExponentialNotAcceptableException(statusCode, problem, responseBody),
                ProblemCodes.RateLimited => new ExponentialRateLimitedException(statusCode, problem, responseBody, retryAfter),
                ProblemCodes.Disabled => new ExponentialDisabledException(statusCode, problem, responseBody),
                ProblemCodes.Internal => new ExponentialServerException(statusCode, problem, responseBody),
                _ => statusCode switch
                {
                    400 => new ExponentialBadRequestException(statusCode, problem, responseBody),
                    401 => new ExponentialUnauthorizedException(statusCode, problem, responseBody),
                    403 => new ExponentialForbiddenException(statusCode, problem, responseBody),
                    404 => new ExponentialNotFoundException(statusCode, problem, responseBody),
                    406 => new ExponentialNotAcceptableException(statusCode, problem, responseBody),
                    429 => new ExponentialRateLimitedException(statusCode, problem, responseBody, retryAfter),
                    >= 500 => new ExponentialServerException(statusCode, problem, responseBody),
                    _ => new ExponentialApiException(statusCode, problem, responseBody),
                },
            };
            exception.RequestUri = requestUri;
            return exception;
        }

        private static string BuildMessage(int statusCode, Problem? problem)
        {
            if (problem is null)
            {
                return "The server answered " + statusCode + ".";
            }

            var text = string.IsNullOrEmpty(problem.Detail) ? problem.Title : problem.Title + ": " + problem.Detail;
            return text + " (" + statusCode + (string.IsNullOrEmpty(problem.Code) ? string.Empty : " " + problem.Code) + ")";
        }
    }

    /// <summary>400: a parameter is not valid.</summary>
    public class ExponentialBadRequestException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialBadRequestException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }

    /// <summary>401: the API key or token is not valid.</summary>
    public class ExponentialUnauthorizedException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialUnauthorizedException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }

    /// <summary>403: not allowed for this user.</summary>
    public class ExponentialForbiddenException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialForbiddenException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }

    /// <summary>404: not there, or not readable by this user.</summary>
    public class ExponentialNotFoundException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialNotFoundException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }

    /// <summary>406: the server cannot answer in JSON.</summary>
    public class ExponentialNotAcceptableException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialNotAcceptableException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }

    /// <summary>429: over the rate limit; wait <see cref="RetryAfter"/> before the next request.</summary>
    public class ExponentialRateLimitedException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        /// <param name="retryAfter">The Retry-After of the answer, if any.</param>
        public ExponentialRateLimitedException(int statusCode, Problem? problem, string? responseBody, TimeSpan? retryAfter)
            : base(statusCode, problem, responseBody)
        {
            RetryAfter = retryAfter;
        }

        /// <summary>How long to wait (the Retry-After header); null when the server did not say.</summary>
        public TimeSpan? RetryAfter { get; }
    }

    /// <summary>The content API is switched off on this installation (problem code disabled).</summary>
    public class ExponentialDisabledException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialDisabledException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }

    /// <summary>5xx: the server failed (problem code internal).</summary>
    public class ExponentialServerException : ExponentialApiException
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="statusCode">The HTTP status.</param>
        /// <param name="problem">The problem the server sent, if any.</param>
        /// <param name="responseBody">The start of the body of the answer, if any.</param>
        public ExponentialServerException(int statusCode, Problem? problem, string? responseBody)
            : base(statusCode, problem, responseBody)
        {
        }
    }
}
